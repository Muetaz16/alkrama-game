using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// Enemy soldier - the behaviour of the web game, on the city's navigation map:
//   calm         strolls round where he appeared
//   sees you     tells the others close by, runs for real cover (a car, a barrier, a wall corner) and fires
//                on the move; behind cover he crouches, pops up (low cover) or leans out (cars, walls) for a
//                burst, ducks again; reloads behind cover; if you can see him while he hides he moves
//   flanker      one in three swings wide round your side before joining in
//   no cover     strafes left / right while firing, keeps 10-24 m away
//   you hide     lobs a grenade at your last spot; everyone runs from a grenade near him
//   lost you     after 6-11 s goes hunting where you were last seen
// Rifle and upper body aim at you; recoil, muzzle flash, tracers, impacts, footsteps, bullets whizzing past.
//
// He is meant to look drilled, not scripted:
//   contact      whoever sees you first drops to a knee and returns fire while his mates run for cover
//   movement     cover to cover in short bounds: sprints the open stretch without firing, backs into the last
//                metres facing you; never more than one or two up at once - the others put rounds down
//   fire         a reaction time, sights must settle, short bursts with a pause to find you again; worse when
//                he moves, at range, late in a burst, when your rounds crack past him or he has been hit
//   cover        leans out either side (whichever has a view) or pops up, never the same rhythm twice, shifts to
//                another position after a few peeks; reloads crouched; ducks at once when shot at
//   search       runs most of the way to where you were, walks the last metres rifle up, stops, looks round,
//                checks two or three more places before he calms down
//   motion       turns, speeds, torso twist, aim and the hand on the rifle are all eased, nothing snaps
//
// He is fierce, and he does not run away:
//   no retreat   he never takes a position further from you than the one he has, and whenever the way he must go
//                leads away from you in a fight (a grenade at his feet, a path round a wall) he goes backwards or
//                sideways with the rifle on you - his back is never turned to you while he moves
//   pressure     quick to react, short pauses behind cover, closes in from cover to cover, keeps firing at the
//                place he last saw you, and comes looking for you again a few seconds after he has lost you
// How he comes into the fight is the spawner's choice (EnemySpawner):
//   BehindCover  starts crouched behind his cover, waits a moment (or lies in wait), then comes for you
//   HoldPost     on a roof edge or balcony: stays there, turns, aims, ducks and fires; never walks, cannot fall
//   ComeOut      walks out of a doorway, or vaults the sill of a ground-floor window, then fights
//   HoldAndFire  stays behind the cover he was put at and fires from it (a rifleman covering open ground); he
//                does not come forward until his time is up or you have closed to 40 m
// The director may also tell him to go round your side (Flank) or not to (NoFlank).
// How well he fights - reaction, pauses, bursts, accuracy, what a round does, how soon he comes looking - is
// read from the difficulty (Difficulty.P); the ADVANCED level holds the numbers this file always had.
public class EnemyAI : Damageable
{
    public static readonly List<EnemyAI> All = new();
    // what he carries (EnemyThreats sets these): machine gunner, sniper, RPG man
    [HideInInspector] public float roleDamage = 1f, roleAccuracy = 1f, roleTempo = 1f; [HideInInspector] public int roleBurst; [HideInInspector] public bool roleSingle;
    public static bool DebugSight; [HideInInspector] public string SightDebug = "";
    public static int ShotsFired, GrenadesThrown;
    public static int MateShots, MateHits;      // rounds fired at men of the player's squad, and those that hit
    public static int BlockedWallShots, VerifiedClearShots; // anti-wall telemetry verified during live playtests
    public static int BackTurns;            // times a man ran from you with his back turned in a fight: must stay 0
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetEnemyStatics() { All.Clear(); MateShots = MateHits = FellBack = WentIn = 0; ShotsFired = GrenadesThrown = BlockedWallShots = VerifiedClearShots = BackTurns = 0; Flinches = InjuredSeen = RagdollDeaths = BlastDeaths = 0; LastDeathClip = ""; }

    // The hero's Meshy moves on him (owner, Dec 2026): a flinch over his upper body when a round hits him (Hit_Reaction,
    // a punch-in-the-face recoil for a round past his head), the wounded man's limp below a third of his health
    // (Injured_Walk, over his legs and spine - his arms keep the rifle), deaths chosen by where he was hit and by what
    // (dying_backwards, Fall_Dead_from_Abdominal_Injury, Dead, BeHit_FlyUp for a blast) - and a moment into the fall
    // the ragdoll takes him (EnemyRagdoll), so he goes down on the kerb, the step, the barrier as they are.
    // Injured_Walk has no stride under him: held in place in the game his stance foot stays under the hips (-2 cm/s
    // back; EnemyProbe B3), so no playback speed keeps it planted - it slides at whatever pace he moves. He drags
    // himself at 0.30 m/s (the slide 30 cm/s, a wounded man's shuffle) and the clip plays at its own tempo
    public const float InjuredAt = 0.35f, InjuredS = 0.30f, InjuredPace = 0.30f;
    public bool Injured => !dead && maxHp > 0 && health < maxHp * InjuredAt;
    float maxHp, flinchW, flinchFor = 0.7f, hurtW; int flinchLayer = -1, hurtLayer = -1; bool blastHit; Vector3 blastFrom; bool injuredCounted;
    static readonly int HurtSpeedP = Animator.StringToHash("HurtSpeed");
    public static int Flinches, InjuredSeen, RagdollDeaths, BlastDeaths; public static string LastDeathClip = "";
    const float Range = 60f, Hearing = 45f;
    const int Mag = 30;
    // paces chosen to sit on the clips (walk 1.92, run 4.8, sprint 7.2, crouch-walk 2.04 m/s) so the feet stay planted
    const float StrollS = 1.6f, TacticalS = 2.1f, ApproachS = 4f, RunS = 4.8f, SprintS = 6.6f, CrouchS = 1.9f, BackS = 3.4f;
    const float ReloadTime = 2.4f, ContactRange = 25f, BoundLen = 14f;
    const float AccNear = 0.30f, AccFar = 0.06f;            // chance per round at 10 m / 60 m, standing still, sights settled
    const float SettleTime = 0.42f, SuppRecover = 0.3f;     // s to steady the sights; suppression lost per second
    const float TwistMax = 40f;                             // how far the torso turns to you before the feet follow
    public enum State { Patrol, Hunt, Cover, Flank, Open, Evade, Post, Enter }
    public State Mode { get; private set; } = State.Patrol;
    public bool Crouched => crouchT > 0.5f;
    public int CoverMoves { get; private set; }
    public bool SeesPlayer => sees;
    public bool IsDead => dead;
    public bool Posted => posted;           // holds a roof edge / balcony: never walks
    public bool Entering => entering;       // on his way out of a door or over a window sill
    public bool Alerted => alerted;
    public bool Holding => holdUntil > 0;   // told to stay behind his cover and fire from there
    public float PathLeft => agent && agent.enabled && agent.isOnNavMesh ? agent.remainingDistance : -1;

    struct CoverSpot { public Vector3 pos, side; public float top; }

    NavMeshAgent agent; CharacterController cc; Animator anim; Transform player; PlayerHealth ph; PlayerController pc;
    Transform rifle, muzzle, flash, gripL, armL, foreL, handL; Transform[] spine; Quaternion rifleLocalRot; Vector3 rifleLocalPos;
    // alive on top of the clips: his breathing and his eyes going over the street (TacticalBreath, the hero's own), a lean
    // out of tall cover, the launcher brought to his shoulder
    Transform neckB, headB, shLB, shRB, armRB; float breathT, headScan, leanA, launchUntil, launchW; int roleShots;
    [HideInInspector] public Transform tube; Vector3 tubeHomeP; Quaternion tubeHomeR; bool tubeHomeSet;
    public static int SuppressShots, MarksmanShifts, Shouldered;
    /// <summary>The belt-fed gun keeps the place you went behind under fire for a few seconds (the others move meanwhile).</summary>
    bool Suppressing => roleBurst > 0 && alerted && !sees && !mateTgt && seenT < 6f && lastSeen.HasValue && player;
    public bool Shouldering => Time.time < launchUntil;
    /// <summary>The launcher man comes up, turns on you and brings the tube to his shoulder: so long before the rocket goes.</summary>
    public void ShoulderRocket(float secs) { if (dead) return; launchUntil = Time.time + secs; Shouldered++; }
    /// <summary>The rocket is away: he gets down again, and is not where he fired from when he next shows himself.</summary>
    public void RocketAway()
    {
        launchUntil = 0; duckUntil = Time.time + 1.4f + R * 0.8f;
        if (peeking) { peeking = false; phaseT = (1.2f + R * 1.2f) * tempo; }
        if (hasCover && !posted) { avoidPos = cover.pos; coverCheckT = 0; } else if (!hasCover) coverRetryAt = 0;
    }
    float raiseW, hitP, hitR, hitVP, hitVR, curSpeed; bool sprinting, wantCrouchNow;
    bool alerted, sees, dead, flanker, flankDone, flankSet, hasCover, peeking, raised;
    int flankSide, ammo = Mag, burst, grenades = 1, strafeDir = 1;
    float seenT = 99, firstSeen = -99, shootT, reloadT, coverCheckT, phaseT, exposedT, stuckT, wanderT, nadeCool,
          crouchT, aimW, recoil, flashOff, tracerOff, staggerUntil, nextLook, distToPlayer = 999, stepDist, lookSeed;
    Vector3? lastSeen; Vector3 wander, home, flankPos, goalSet = new Vector3(1e6f, 0, 1e6f);
    CoverSpot cover;
    // discipline: suppression (0-1), sight settle (0-1), reaction, timers that differ per man so they never move in step
    float supp, settle, react = 0.45f, tempo = 1, huntAfter = 7, contactUntil, duckUntil, flinchUntil, hurtUntil, coverRetryAt,
          heardShot, scanT, idleYaw, openT, yawVel, twist, aimPitch, aimErr = 180, ikW = 1;
    bool bounding, support, scanning, searching, dashing, mateMoving, hasAim;
    int peeksLeft, peekSide, burstShot, searchLeft, matesPeek, matesCover, blockedShotStreak;
    Vector3 peekPos, dashPos, aimPoint, avoidPos = new Vector3(1e6f, 0, 1e6f);
    // how he came into the fight (set by the spawner before Start), and the push that keeps him coming
    bool posted, entering, pushy, backing, backCounted, huntOnExit, holdPush;
    float ambushUntil, pushAt, stallT, backT, hopT = -1, hopH, sightRange = Range, holdFor, holdUntil, holdTop;
    int routeI, hopLeg = -1, flankOrder;    // flankOrder: 0 his own choice, +1 / -1 round that side, 2 straight at you
    Vector3[] route; Vector3 coverDir, hopFrom, scriptVel;
    static readonly RaycastHit[] rayBuf = new RaycastHit[64];
    static readonly Collider[] colBuf = new Collider[384];
    static int spawnCount;
    static Texture2D flashTex;      // sounds are CombatAudio, tracers / impacts / blood are CombatFx
    static readonly int VelX = Animator.StringToHash("VelX"), VelZ = Animator.StringToHash("VelZ"),
        CrouchP = Animator.StringToHash("Crouch"), AnimSpeed = Animator.StringToHash("AnimSpeed"), RaiseP = Animator.StringToHash("Raise");

    static float R => Random.value;
    static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

    void Start()
    {
        health = Difficulty.P.enemyHealth; fallsOver = false;
        lookSeed = Random.Range(0f, 6.28f);
        cc = GetComponent<CharacterController>(); anim = GetComponentInChildren<Animator>();
        maxHp = health;
        if (anim) { flinchLayer = anim.GetLayerIndex("Flinch"); hurtLayer = anim.GetLayerIndex("Hurt"); }
        pc = FindFirstObjectByType<PlayerController>();
        if (pc) { player = pc.transform; ph = pc.GetComponent<PlayerHealth>(); }
        All.Add(this);
        NoClip.ForMan(gameObject);                 // never through a wall, a rack, a car (NoClip)
        var dp = Difficulty.P;
        flanker = spawnCount++ % 5 >= 5 - Mathf.RoundToInt(dp.flank * 5); flankSide = R < 0.5f ? -1 : 1;      // two in five go round your side (ADVANCED)
        if (flankOrder == 2) flanker = false; else if (flankOrder != 0) { flanker = true; flankSide = flankOrder; }
        nadeCool = 4 + R * 5; grenades = dp.grenades;
        tempo = (0.85f + R * 0.4f) * dp.tempo; huntAfter = (4 + R * 3) * dp.huntAfter; nextLook = Time.time + R * 0.1f;      // nobody shares a clock
        heardShot = WeaponController.LastShotTime; idleYaw = transform.eulerAngles.y;
        // High-readability desert-khaki insurgent kit + subtle shadow readability floor so enemies NEVER vanish into dark shadows at dawn/sunset/night
        // his own character's body (EnemyLook, owner Dec 2026), its own textures - not lightened with the old kit below
        var lookBody = EnemyLook.Apply(gameObject);
        foreach (var r in GetComponentsInChildren<Renderer>())
            if (r != lookBody)
            foreach (var m in r.materials)
            {
                if (m.HasProperty("_BaseColor"))
                {
                    var c = m.GetColor("_BaseColor");
                    m.SetColor("_BaseColor", new Color(Mathf.Min(1.9f, c.r * 1.95f + 0.14f), Mathf.Min(1.65f, c.g * 1.62f + 0.11f), Mathf.Min(1.25f, c.b * 1.18f + 0.06f), 1f));
                }
                if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", new Color(0.032f, 0.027f, 0.02f));
                SoldierUniform.Matte(m);
            }
        // his jalabiya, a plain colour of his own (EnemyRobe; the tint above is for the rest of his kit)
        var robe = GetComponent<EnemyRobe>(); if (robe) robe.Colour();
        // Distinct light-sand headwrap/shemagh collar + chest contrast so hostiles read clearly against dark alleys and are unmistakably distinct from friendly SWAT
        if (anim && !(robe && robe.wrap) && !lookBody)     // the robed men have their own head cloth
        {
            var headB = anim.GetBoneTransform(HumanBodyBones.Head);
            if (headB)
            {
                var wrap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                wrap.name = "EnemyShemagh"; Destroy(wrap.GetComponent<Collider>());
                wrap.transform.SetParent(headB, false);
                wrap.transform.localPosition = new Vector3(0f, -0.05f, 0f);
                wrap.transform.localScale = new Vector3(0.24f, 0.065f, 0.24f);
                var wrapMat = Rp.Lit("EnemyShemagh", new Color(0.76f, 0.67f, 0.50f), 0.0f, 0.15f);
                if (wrapMat.HasProperty("_EmissiveColor")) wrapMat.SetColor("_EmissiveColor", new Color(0.04f, 0.035f, 0.024f));
                wrap.GetComponent<MeshRenderer>().sharedMaterial = wrapMat;
            }
        }
        if (anim)
        {
            var list = new List<Transform>();
            foreach (var bone in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest }) { var t = anim.GetBoneTransform(bone); if (t) list.Add(t); }
            spine = list.ToArray();
            armL = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm); foreL = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm); handL = anim.GetBoneTransform(HumanBodyBones.LeftHand);
            neckB = anim.GetBoneTransform(HumanBodyBones.Neck); headB = anim.GetBoneTransform(HumanBodyBones.Head); armRB = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
            shLB = anim.GetBoneTransform(HumanBodyBones.LeftShoulder); shRB = anim.GetBoneTransform(HumanBodyBones.RightShoulder);
        }
        SetupGun();
        SetupFx();

        // a man on a roof, or still inside his doorway, is not on the walkable map: he gets no agent (yet)
        if (posted || entering) { var a = GetComponent<NavMeshAgent>(); if (a) a.enabled = false; }
        else MakeAgent();
        home = wander = transform.position;
        if (holdFor > 0 && player && !posted && !entering)
        {
            // a rifleman covering open ground: he knows where you are, the cover he was put behind is his cover,
            // and he fights from it (down, up for a burst, down) without looking for a better one
            holdUntil = Time.time + holdFor;
            hasCover = true; cover = new CoverSpot { pos = transform.position, side = new Vector3(-coverDir.z, 0, coverDir.x), top = holdTop };
            // (not while the player is still creeping in unseen: a man put in his place then holds it without knowing
            //  where anyone is - Dec 2026, the defects log: the streets' garrisons, made while he lay behind the rock,
            //  each started out knowing where he was)
            if (!Stealth) { alerted = true; Known(player.position); }
            flankDone = true;
            coverCheckT = holdFor; peeksLeft = 9999; phaseT = (0.6f + R * 2.4f) * tempo;
        }
    }

    void MakeAgent()
    {
        agent = GetComponent<NavMeshAgent>(); if (!agent) agent = gameObject.AddComponent<NavMeshAgent>();
        agent.enabled = true;
        agent.radius = 0.35f; agent.height = 1.8f; agent.baseOffset = 0;
        agent.acceleration = 11f; agent.angularSpeed = 0;      // a man takes half a second to get up to a run agent.updateRotation = false; agent.autoBraking = true;
        agent.stoppingDistance = 0.25f; agent.obstacleAvoidanceType = ObstacleAvoidanceType.MedQualityObstacleAvoidance;
        agent.avoidancePriority = Random.Range(30, 70);
        if (NavMesh.SamplePosition(transform.position, out var nh, 4f, NavMesh.AllAreas)) agent.Warp(nh.position);
    }

    // the agent only exists and is only asked anything while he is on the walkable map
    bool OnNav => agent && agent.enabled && agent.isOnNavMesh;
    Vector3 Vel => OnNav ? agent.velocity : scriptVel;

    // ---------- how he comes into the fight (called by the spawner straight after it makes him) ----------
    // crouched behind his cover ('towards' points at it); after 'wait' seconds he comes for you (wait below 0:
    // he stays there until he sees or hears you)
    public void BehindCover(Vector3 towards, float wait)
    {
        towards.y = 0; coverDir = towards.sqrMagnitude > 1e-4f ? towards.normalized : transform.forward;
        crouchT = 1;
        if (wait < 0) ambushUntil = float.MaxValue;
        else { ambushUntil = Time.time + Mathf.Max(0.1f, wait); pushy = true; }
    }

    // a static firing position (roof edge, balcony): he stays where he was put
    public void HoldPost() { posted = true; }

    // behind his cover ('towards' points at it, 'top' is how high it stands) he stays, and fires from it for
    // 'seconds' or until you are within 40 m - then, if 'thenPush', he comes for you like the others
    public void HoldAndFire(Vector3 towards, float top, float seconds, bool thenPush = true)
    {
        towards.y = 0; coverDir = towards.sqrMagnitude > 1e-4f ? towards.normalized : transform.forward;
        crouchT = 1; holdFor = Mathf.Max(1f, seconds); holdTop = top; holdPush = thenPush;
    }

    // the hold is over in 'after' seconds at the latest (you have left the ground he was covering)
    public void Release(float after) { if (holdUntil > 0) holdUntil = Mathf.Min(holdUntil, Time.time + Mathf.Max(0.05f, after)); else holdFor = Mathf.Min(holdFor, Mathf.Max(1f, after)); }

    // how far he can see and fire (60 m unless told): men covering open ground and men on roofs see further
    public void LongRange(float metres) { sightRange = Mathf.Max(Range, metres); }

    // go round your side before he joins in (+1 / -1: which side), or come straight at you
    public void Flank(int side) { flankOrder = side < 0 ? -1 : 1; if (agent) { flanker = true; flankSide = flankOrder; flankDone = flankSet = false; } }
    public void NoFlank() { flankOrder = 2; flanker = false; }

    // out of a building: from the doorway's 'inside' point through the threshold into the street; a window's
    // sill is vaulted. He is moved by hand along that line (indoors there is no walkable map to rely on)
    public void ComeOut(EnemyDoorway d, bool thenHunt = true)
    {
        if (!d) return;
        huntOnExit = thenHunt;
        var th = d.transform.position; var f = d.transform.forward; f.y = 0;
        if (f.sqrMagnitude < 1e-4f) f = th - d.inside;
        f.y = 0; f.Normalize();
        Vector3 Ground(Vector3 p) => Physics.Raycast(p + Vector3.up * 1.2f, Vector3.down, out var g, 3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? g.point : p;
        var outside = Ground(th + f * 1.9f);
        if (d.window)
        {
            route = new[] { th - f * 0.6f, Ground(th + f * 0.9f), outside };
            hopLeg = 1; hopH = Mathf.Max(d.sill, 0.3f) + 0.3f;
        }
        else route = new[] { th, outside };
        routeI = 0; hopT = -1; entering = true;
        transform.position = d.inside;
        var look = th - d.inside; look.y = 0; if (look.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(look);
        d.open?.Invoke();
    }

    // ---------- falling back (StreetGarrison: his street has lost too many men) ----------
    // He gets out of the open to a place further from you - a lane, a corner, a doorway - backing and firing while
    // you can see him (the rule below: never his back to you). At a doorway he goes in and holds the room; anywhere
    // else he goes down behind what is there and fights from it for a while before he comes again.
    Vector3? fallTo; EnemyDoorway fallDoor; float fallUntil;
    public bool FallingBack => fallTo.HasValue;
    public static int FellBack, WentIn;
    public void FallBack(Vector3 to, EnemyDoorway door)
    {
        if (dead || posted || entering || !OnNav) return;
        fallTo = to; fallDoor = door; fallUntil = Time.time + 14f;
        holdUntil = 0; holdFor = 0; ambushUntil = 0; hasCover = false; peeking = dashing = false; alerted = true;
        if (player) Known(player.position);
        FellBack++;
    }
    void FallBackDone(Vector3 pos)
    {
        var door = fallDoor; fallTo = null; fallDoor = null;
        if (door && !door.window && Flat(pos, door.transform.position) < 2.6f)
        {
            // into the building: through the threshold to the room behind it, and he holds it from there
            if (agent) agent.enabled = false;
            route = new[] { door.transform.position, door.inside }; routeI = 0; hopLeg = -1; hopT = -1;
            entering = true; huntOnExit = false; door.open?.Invoke(); WentIn++;
            return;
        }
        var toP = player ? player.position - pos : transform.forward; toP.y = 0;
        coverDir = toP.sqrMagnitude > 0.01f ? toP.normalized : transform.forward;
        hasCover = true; cover = new CoverSpot { pos = pos, side = new Vector3(-coverDir.z, 0, coverDir.x), top = 1f };
        holdUntil = Time.time + 8f + R * 6f; holdPush = true; coverCheckT = 10f; peeksLeft = 9999; phaseT = (0.6f + R * 1.4f) * tempo;
        home = wander = pos;
    }

    // told to go and find you: like Alert, and from now on he keeps coming back for you whenever he has lost you
    public void Hunt(Vector3 at)
    {
        if (dead) return;
        pushy = true; ambushUntil = 0; alerted = true;
        if (!sees) { Known(at); seenT = Mathf.Max(seenT, huntAfter + 0.1f); }
    }

    // the end of the way out: onto the walkable map if there is one here, else he fights from the doorway
    void EndEntrance()
    {
        entering = false; scriptVel = Vector3.zero; route = null;
        if (NavMesh.SamplePosition(transform.position, out var h, 3f, NavMesh.AllAreas) && Mathf.Abs(h.position.y - transform.position.y) < 1.5f) MakeAgent();
        else posted = true;
        home = wander = transform.position; idleYaw = transform.eulerAngles.y;
        if (huntOnExit && player) Hunt(player.position);
    }

    void OnDestroy() { All.Remove(this); }

    // ---------- setup ----------
    void SetupGun()
    {
        var hand = anim ? anim.GetBoneTransform(HumanBodyBones.RightHand) : null; if (!hand) return;
        foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == "Rifle") rifle = t;
        if (!rifle) { rifle = new GameObject("Rifle").transform; rifle.SetParent(hand, false); }
        // measure the hold in the "idle aiming" pose (rifle pointing straight ahead), like the web game
        var culling = anim.cullingMode; anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;   // off-screen it would skip the pose
        anim.SetFloat(VelX, 0); anim.SetFloat(VelZ, 0); anim.SetFloat(RaiseP, 1f); anim.SetBool(CrouchP, false);
        anim.Play("Locomotion", 0, 0f);
        anim.Update(0f); anim.Update(0f);
        var mid = anim.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
        var palm = mid ? Vector3.Lerp(hand.position, mid.position, 0.6f) : hand.position;
        var rot = Quaternion.LookRotation(transform.forward, Vector3.up);
        rifle.SetPositionAndRotation(palm - rot * new Vector3(0, -0.04f, 0), rot);
        rifle.SetParent(hand, true);
        foreach (Transform c in rifle) Destroy(c.gameObject);
        var gun = GunFactory.AK(rifle, false);
        foreach (var r in gun.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        muzzle = GunFactory.Find(gun, "Muzzle"); gripL = GunFactory.Find(gun, "GripL");
        rifleLocalPos = rifle.localPosition; rifleLocalRot = rifle.localRotation;
        anim.cullingMode = culling;
    }

    void SetupFx()
    {
        if (!flashTex) flashTex = FlashTexture(64);
        if (muzzle)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(q.GetComponent<Collider>());
            q.name = "Flash"; flash = q.transform; flash.SetParent(muzzle, false); flash.localScale = Vector3.one * 0.56f;
            var mr = q.GetComponent<MeshRenderer>(); mr.material = new Material(Rp.Fx) { mainTexture = flashTex };
            mr.material.SetColor("_Color", Rp.Glow(new Color(8.5f, 5.8f, 2.2f, 1f), new Color(4.2f, 3.0f, 1.5f, 1f)));
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var fl = q.AddComponent<Light>(); fl.type = LightType.Point; fl.range = Rp.Light(12f, 6f); fl.intensity = Rp.Light(9000f, 4f); fl.color = new Color(1f, 0.76f, 0.36f);
            q.SetActive(false);
        }
    }

    // ---------- senses ----------
    Vector3 Eye => transform.position + Vector3.up * (1.6f - 0.55f * crouchT);
    Vector3 PlayerTarget => player.position + Vector3.up * (pc && pc.crouch ? 0.95f : 1.4f) + (pc ? player.right * pc.Lean * 0.3f : Vector3.zero);

    bool FirstHit(Vector3 a, Vector3 b, out RaycastHit first, bool skipPlayer)
    {
        first = default; float best = float.MaxValue; bool any = false;
        var d = b - a; float len = d.magnitude; if (len < 0.01f) return false;
        // CRITICAL: Hit backfaces too so an enemy behind a single-sided exterior building wall NEVER sees or shoots through it!
        bool prevBF = Physics.queriesHitBackfaces;
        Physics.queriesHitBackfaces = true;
        try
        {
            int n = Physics.RaycastNonAlloc(a, d / len, rayBuf, len, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);   // shared buffer: no garbage
            for (int i = 0; i < n; i++)
            {
                var h = rayBuf[i];
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (skipPlayer && player && h.collider.transform.IsChildOf(player)) continue;
                if (h.collider.GetComponentInParent<EnemyAI>()) continue;
                if (h.distance < best) { best = h.distance; first = h; any = true; }
            }
        }
        finally { Physics.queriesHitBackfaces = prevBF; }
        return any;
    }

    // ---------- the infiltration: men who do not know you are there ----------
    // While the player is creeping up behind the shore rocks (MissionDirector sets Stealth), a man who has not been
    // alerted does not see him the instant a line of sight opens. He NOTICES him, over time: quickly close by, slowly
    // far off; much more slowly a man who is crouched, and hardly at all one who lies flat; a man who keeps still is
    // harder to pick out than one who moves, a running one is seen at once; at the edge of his view less than in the
    // middle of it. 'Suspicion' runs from 0 to 1; at 1 he has seen you, and he shouts it to his mates. Out of sight
    // it fades again. Right behind him he hears you, unless you are crouched and slow.
    public static bool Stealth;
    public float Suspicion => aware;
    float aware, lastLookAt;
    PlayerController pcStealth;

    void Look()
    {
        if (!player || (ph && ph.Dead)) { sees = false; return; }
        var cam = Camera.main;
        Vector3 pEye = cam ? cam.transform.position : PlayerTarget;
        var to = pEye - Eye; distToPlayer = to.magnitude;
        bool sneaking = Stealth && !alerted;
        if (sneaking && !pcStealth) pcStealth = player.GetComponent<PlayerController>();
        bool quietMove = sneaking && pcStealth && (pcStealth.crouch || pcStealth.prone) && pcStealth.Speed < 2.6f;
        float angle = Vector3.Angle(transform.forward, to);
        // How awake he is goes with the level (Difficulty): how wide he sees either side of where he faces, and the
        // distance inside which he has a man whichever way he faces. That distance is for a man ON HIS FEET; one who is
        // crouched gets nearer (x 0.6), one creeping low and slow much nearer (x 0.3), one flat on the ground nearest
        // (x 0.2) - or there would be no creeping up on anyone on the hardest level (22 m all round).
        var dpl = Difficulty.P;
        float cone = sneaking ? dpl.visionHalfAngle : Mathf.Max(75f, dpl.visionHalfAngle);
        float inst = !sneaking ? Mathf.Max(8f, dpl.instantDetectDist)
                   : Mathf.Max(quietMove ? 1.4f : 3.5f, dpl.instantDetectDist * (pcStealth && pcStealth.prone ? 0.2f : quietMove ? 0.3f : pcStealth && pcStealth.crouch ? 0.6f : 1f));
        bool inView = alerted || distToPlayer < inst || angle < cone;
        bool was = sees;
        // STRICT BI-DIRECTIONAL VISIBILITY: enemy only sees player if BOTH Eye->Player AND Player->Eye are clear (glass allowed, solid walls NEVER)
        sees = distToPlayer < sightRange && inView && ClearLineBothWays(Eye, pEye);
        float lookDt = Mathf.Clamp(Time.time - lastLookAt, 0f, 0.5f); lastLookAt = Time.time;
        if (sneaking)
        {
            if (sees && !DiverIntro.Running)        // (nobody notices him in the opening scene: the player is not yet at the controls)
            {
                // how fast he notices falls off steeply with distance: about 1.6 a second at 4 m, 0.4 at 20 m, 0.08 at 40 m
                float k = 2.2f * Mathf.Exp(-distToPlayer / 12.5f);
                if (pcStealth)
                {
                    if (pcStealth.prone) k *= 0.18f; else if (pcStealth.crouch) k *= 0.42f;
                    float v = pcStealth.Speed; k *= v < 0.3f ? 0.5f : v > 4.2f ? 2.4f : Mathf.Lerp(0.8f, 1.5f, Mathf.InverseLerp(0.3f, 4.2f, v));
                }
                k *= Mathf.Lerp(1f, 0.4f, Mathf.Clamp01(angle / cone)) * dpl.awarenessRate;
                aware = distToPlayer < inst ? 1f : aware + k * lookDt;          // that close and in plain sight: at once
            }
            else aware = Mathf.Max(0f, aware - lookDt * 0.12f);
            if (aware < 1f) sees = false;
            else
            {
                Debug.Log($"[stealth] {name} saw the player at {distToPlayer:F0} m");
                alerted = true;
            }
        }
        if (DebugSight)
        {
            string B(Vector3 a, Vector3 b) => FirstHitSkip(a, b, null, out var bh) ? $"{bh.collider.name}<{(bh.collider.transform.parent ? bh.collider.transform.parent.name : "-")}> at {bh.distance:F1} m" : "nothing";
            SightDebug = $"{distToPlayer:F0} m of {sightRange:F0}, in view {inView}, alerted {alerted}, sees {sees}; eye to camera meets {B(Eye, pEye)}; camera to eye meets {B(pEye, Eye)}";
        }
        // The player does not come alone. A man who cannot see the player but can see one of his squad fights
        // THAT man: turns on him, fires at him, hurts him. (He used to be blind to the squad - they shot him down
        // from the open while he looked for a player who was round a corner, and he never fired a round.)
        if (sees) mateTgt = null;
        else if (Time.time >= mateLookAt)
        {
            mateLookAt = Time.time + 0.3f + R * 0.15f; mateTgt = null; float best = Mathf.Min(sightRange, 75f);
            for (int li = 0; li < 2; li++) foreach (var m in li == 0 ? SquadManager.Mates : SquadManager.Troopers)     // the squad, and the BTR's men
            {
                if (!m || m.IsDown || !m.gameObject.activeInHierarchy) continue;
                var mp = m.transform.position + Vector3.up * 1.25f; float d = Vector3.Distance(Eye, mp);
                if (d >= best || !(alerted || d < 8f || Vector3.Angle(transform.forward, mp - Eye) < 75f)) continue;
                if (ClearLineBothWays(Eye, mp)) { best = d; mateTgt = m; }
            }
            if (mateTgt)
            {
                if (!mateWas) { mateSeenAt = Time.time; settle = 0; }
                alerted = true;
            }
            mateWas = mateTgt;
        }
        // what the mates near him are doing (read by the cover logic: who is up and moving, who is peeking)
        int near = 0, holders = 0; mateMoving = false; matesPeek = matesCover = 0;
        foreach (var o in All)
        {
            if (o == this || o.dead || Flat(o.transform.position, transform.position) > 40f) continue;
            near++; if (o.bounding) mateMoving = true;
            if (o.support && Time.time < o.contactUntil) holders++;
            if (o.hasCover) { matesCover++; if (o.peeking) matesPeek++; }
        }
        if (sees)
        {
            if (!was && seenT > 3f)
            {
                firstSeen = Time.time; react = (0.18f + R * 0.17f + (alerted ? 0 : 0.12f)) * Difficulty.P.react;     // takes a moment to react, longer if surprised
                settle = 0; contactUntil = 0;
                if (distToPlayer < ContactRange) flankDone = true;                        // too close to go round you: fight
                if (distToPlayer < ContactRange && !AtCover && !posted && !entering)
                {
                    // contact drill: the first to see you holds and returns fire, the rest get one burst off and move
                    support = near == 0 || holders * 2 < near;
                    contactUntil = Time.time + react + (near == 0 ? 1.1f + R * 0.6f : support ? 2.2f + R * 1.2f : 0.5f + R * 0.4f);
                }
            }
            alerted = true; Known(player.position);
            foreach (var o in All)                                       // shouts it to his mates
                if (o != this && !o.dead && Flat(o.transform.position, transform.position) < 35f) o.Alert(player.position);
        }
        else if (Time.time - WeaponController.LastShotTime < 0.3f && distToPlayer < Mathf.Min(Hearing, WeaponController.LastShotHeard)) { alerted = true; Known(player.position); }
    }

    bool AtCover => hasCover && Flat(transform.position, cover.pos) < 0.9f;

    // fresh word of where you are: drop any search he was on
    void Known(Vector3 at) { lastSeen = at; searching = scanning = false; searchLeft = 2 + (lookSeed > 3.14f ? 1 : 0); }

    /// <summary>The infiltration begins: he does not know the player is anywhere near. A man put behind cover to hold
    /// it stays crouched there, watching; the others stand their ground and look up and down the street. From now on
    /// he has to notice the player (Stealth) or hear him before he fights.</summary>
    public void Unaware()
    {
        if (dead) return;
        alerted = sees = false; lastSeen = null; aware = 0; searching = scanning = peeking = false; mateTgt = null;
        pushy = false; seenT = 99; idleYaw = transform.eulerAngles.y; home = wander = transform.position;
        if (hasCover && !posted) ambushUntil = float.MaxValue;
    }

    // told where the player is: he joins the fight
    public void Alert(Vector3 at)
    {
        if (dead) return;
        alerted = true; if (!sees) Known(at);
    }

    // your shot: did it crack past him? Then he ducks, loses his aim for a while and knows roughly where you are
    void Incoming()
    {
        var cam = Camera.main; if (!cam || !player) return;
        Vector3 f = cam.transform.forward, o = cam.transform.position;
        o += f * Mathf.Max(0, Vector3.Dot(player.position + Vector3.up * 1.5f - o, f) + 0.6f);        // start past your own body (third person)
        var c = transform.position + Vector3.up * 1.1f - o;
        float along = Vector3.Dot(c, f); if (along < 1f || along > 160f) return;
        float miss = (c - f * along).magnitude; if (miss > 2.2f) return;
        if (along > 3f && FirstHit(o, o + f * (along - 2.5f), out _, true)) return;                    // stopped by a wall well short of him
        supp = Mathf.Min(1, supp + Mathf.Lerp(0.45f, 0.2f, miss / 2.2f));
        duckUntil = Time.time + 0.5f + R * 0.6f; flinchUntil = Time.time + 0.3f + R * 0.2f; hitVP += 3.5f;
        alerted = true; if (!sees) Known(player.position);
        if (peeking) { peeking = false; phaseT = (1f + R * 1.5f) * tempo; }                          // back down behind it
        if (!hasCover) coverRetryAt = 0;
    }

    // ---------- cover ----------
    // real cover: the far side (from you) of a car / barrier / drum / sandbag wall, or a building corner
    bool PickCover(Vector3 threat, out CoverSpot best)
    {
        CoverSpot bestSpot = default; float bestScore = float.MaxValue; bool found = false;
        var tChest = threat + Vector3.up * 1.3f;
        // no retreat: a position may be level with him or nearer to you, never further back (right on top of you he
        // may give a few steps, to 12 m at most)
        float back = Mathf.Max(Flat(transform.position, threat) + 3f, 12f);
        void Try(Vector3 spot, float top, Vector3 side)
        {
            if (!NavMesh.SamplePosition(spot, out var h, 0.9f, NavMesh.AllAreas) || h.position.y < -0.3f || h.position.y > 0.8f) return;
            var p = h.position; float dP = Flat(p, threat);
            if (dP < 7f || dP > 45f || dP > back) return;
            foreach (var o in All) if (o != this && o.hasCover && Flat(o.cover.pos, p) < 2.5f) return;     // don't bunch up
            // crouched he must be hidden: three rays at 0.95 m (left, middle, right) all stopped close to him
            var perp = Vector3.Cross(Vector3.up, (tChest - p).normalized) * 0.3f;
            for (int k = -1; k <= 1; k++)
                if (!FirstHit(p + Vector3.up * 0.95f + perp * k, tChest + perp * k, out var hit, true) || hit.distance > 2.2f) return;
            // nearest first, about 13 m from you (he closes in); a long run in the open costs extra (short bounds),
            // and so does the position he is leaving (after a few peeks you know where he is)
            float dS = Flat(transform.position, p);
            float score = dS + Mathf.Max(0, dS - BoundLen) + Mathf.Abs(dP - 13f) * 0.5f + (Flat(p, avoidPos) < 2.5f ? 14f : 0);
            if (score < bestScore) { bestScore = score; bestSpot = new CoverSpot { pos = p, top = top, side = side }; found = true; }
        }
        // objects: cars, barriers, sandbags, drums - anything 0.8-3 m tall and up to 7 m long standing on the street
        int nCol = Physics.OverlapSphereNonAlloc(transform.position, 22f, colBuf, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int ci = 0; ci < nCol; ci++)
        {
            var c = colBuf[ci];
            if (c.transform.IsChildOf(transform) || (player && c.transform.IsChildOf(player)) || c.GetComponentInParent<EnemyAI>()) continue;
            var b = c.bounds;
            float len = Mathf.Max(b.size.x, b.size.z);
            if (b.min.y > 0.6f || b.size.y < 0.8f || b.size.y > 3.2f || len > 7f || len < 0.5f) continue;
            var away = b.center - threat; away.y = 0; if (away.sqrMagnitude < 1e-3f) continue; away.Normalize();
            float ext = b.extents.x * Mathf.Abs(away.x) + b.extents.z * Mathf.Abs(away.z);
            Try(new Vector3(b.center.x, 0, b.center.z) + away * (ext + 0.55f), b.max.y, new Vector3(-away.z, 0, away.x));
        }
        // walls and corners: points round him, kept only if a wall really shields them
        for (int i = 0; i < 14; i++)
        {
            var r = Random.insideUnitCircle * 15f;
            var p = transform.position + new Vector3(r.x, 0, r.y);
            var away = p - threat; away.y = 0; away.Normalize();
            Try(p, 3f, new Vector3(-away.z, 0, away.x));
        }
        best = bestSpot;
        return found;
    }

    // ---------- every frame ----------
    void Update()
    {
        if (dead) return;
        if (probeStill) { ProbeStill(Time.deltaTime); return; }
        float dt = Time.deltaTime, now = Time.time;
        if (reloadT > 0) { reloadT -= dt; if (reloadT <= 0) ammo = Mag; }
        if (now >= nextLook) { nextLook = now + 0.15f; Look(); }
        if (sees) seenT = 0; else seenT += dt;
        supp = Mathf.MoveTowards(supp, 0, dt * SuppRecover);
        if (WeaponController.LastShotTime != heardShot) { heardShot = WeaponController.LastShotTime; Incoming(); }
        // holding his cover: over when the time is up or you have closed in - from then on he fights like the rest
        if (holdUntil > 0 && (now >= holdUntil || distToPlayer < 40f)) { holdUntil = 0; coverCheckT = 0; peeksLeft = 0; if (holdPush) pushy = true; }

        Vector3? goal = null, face = null; float speed = 0; bool wantCrouch = false, canShoot = false, weaponUp = false;
        bounding = false; scriptVel = Vector3.zero;
        var pos = transform.position;
        var nade = posted || entering ? null : EnemyGrenade.Near(pos, EnemyGrenade.Radius + 1.5f);
        if (entering)
        {
            // on his way out of the building: to the threshold and through it, or up and over the window sill
            Mode = State.Enter; weaponUp = alerted; speed = ApproachS;
            var target = route[routeI]; Vector3 p;
            if (routeI == hopLeg)
            {
                if (hopT < 0) { hopT = 0; hopFrom = pos; }
                hopT += dt / 0.6f; float u = Mathf.Clamp01(hopT);
                p = Vector3.Lerp(hopFrom, target, u); p.y += Mathf.Sin(u * Mathf.PI) * hopH;
                wantCrouch = u > 0.2f && u < 0.8f;                                  // knees up over the sill
                if (u >= 1f) { routeI++; hopT = -1; }
            }
            else
            {
                p = Vector3.MoveTowards(pos, target, ApproachS * dt);
                if ((p - target).sqrMagnitude < 0.0025f) routeI++;
            }
            scriptVel = (p - pos) / Mathf.Max(dt, 1e-4f); scriptVel.y = 0;
            var ahead = target - pos; ahead.y = 0; if (ahead.sqrMagnitude > 0.04f) face = pos + ahead;
            transform.position = p; pos = p;
            if (routeI >= route.Length) EndEntrance();
        }
        else if (posted)
        {
            // a static firing position: he does not walk. Calm, he stands and watches the street below; in a fight
            // he is down behind the edge, comes up for a burst, and goes down again - sooner when shot at
            Mode = State.Post;
            if (!alerted) face = pos + Quaternion.Euler(0, idleYaw + Mathf.Sin(now * 0.4f + lookSeed) * 50f, 0) * Vector3.forward;
            else
            {
                var threat = sees ? player.position : lastSeen ?? (player ? player.position : pos);
                face = threat; weaponUp = true;
                phaseT -= dt * (peeking ? 1f : 1f / (1f + supp * 0.8f));
                if (!peeking)
                {
                    wantCrouch = true;
                    if (ammo < 10 && reloadT <= 0) reloadT = ReloadTime;
                    if (phaseT <= 0 && reloadT <= 0 && now >= duckUntil) { peeking = true; peekSide = 0; settle = 0; phaseT = (1.6f + R * 1.8f) * tempo; }
                }
                else
                {
                    // Must finish rising above the rooftop parapet / window sill before firing so player ALWAYS sees him!
                    canShoot = sees && crouchT < 0.28f;
                    if (phaseT <= 0 || ammo <= 0 || reloadT > 0) { peeking = false; phaseT = (0.9f + R * 1.2f) * tempo; }
                }
                if (!sees && seenT > 20f) { alerted = peeking = false; lastSeen = null; idleYaw = transform.eulerAngles.y; }   // you are gone: back to watching
            }
        }
        else if (nade)
        {
            // grenade! get clear of it (if that is away from you he goes backwards, see below - no turning tail)
            var away = pos - nade.position; away.y = 0;
            goal = pos + away.normalized * 8f; speed = SprintS; hasCover = false; coverRetryAt = 0; peeking = dashing = false; Mode = State.Evade;
        }
        else if (fallTo.HasValue)
        {
            // falling back to the place he was given (see FallBack)
            Mode = State.Evade; goal = fallTo; speed = RunS; weaponUp = true; canShoot = sees && distToPlayer < 35f;
            if (Flat(pos, fallTo.Value) < 1.3f || now > fallUntil) FallBackDone(pos);
        }
        else if (!alerted)
        {
            Mode = State.Patrol;
            if (ambushUntil > 0)
            {
                // behind his cover, low, facing it: waiting for the moment to come for you
                wantCrouch = true; face = pos + coverDir;
                if (now >= ambushUntil) { ambushUntil = 0; if (player) Hunt(player.position); }
            }
            else
            {
                wanderT -= dt;
                if (wanderT <= 0)
                {
                    wanderT = 5 + R * 6;
                    var r = Random.insideUnitCircle * 7f; wander = home + new Vector3(r.x, 0, r.y);
                }
                if (Flat(pos, wander) > 0.6f) { goal = wander; speed = StrollS; idleYaw = transform.eulerAngles.y; }
                // stands and looks up and down the street (round the heading he arrived with - not round himself, that made him spin)
                // (how far round: the level - an arc in front of him, half the circle, most of it, all of it)
                else { int lv = (int)Difficulty.Current; face = pos + Quaternion.Euler(0, idleYaw + Mathf.Sin(now * (lv >= 3 ? 0.7f : lv == 2 ? 0.55f : 0.45f) + lookSeed) * (lv <= 0 ? 55f : lv == 1 ? 90f : lv == 2 ? 140f : 180f), 0) * Vector3.forward; }
                // he does not settle down: after a short while he goes after you again
                if (pushy && player && now >= pushAt && !(ph && ph.Dead)) Hunt(player.position);
            }
        }
        else if (!sees && seenT > huntAfter && lastSeen.HasValue && holdUntil <= 0)
        {
            // lost you for a while: go and look where you were last seen - quickly while it is far, then slow,
            // rifle up; stop there and look round, then check a couple of places near by before standing down
            Mode = State.Hunt; hasCover = false; peeking = dashing = false;
            float d = Flat(pos, lastSeen.Value);
            if (d > 1.8f && !scanning)
            {
                bool close = d < 14f;
                goal = lastSeen; speed = close ? TacticalS : RunS; weaponUp = close; idleYaw = transform.eulerAngles.y;
                // as far as the walkable map goes and still not there (you are somewhere he cannot get to): look round from here
                stallT = OnNav && !agent.pathPending && now >= staggerUntil && Vel.sqrMagnitude < 0.04f ? stallT + dt : 0;
                if (stallT > 1.5f) { stallT = 0; lastSeen = pos; }
            }
            else
            {
                if (!scanning) { scanning = true; scanT = 1.2f + R * 1.4f; }
                scanT -= dt; weaponUp = true;
                face = pos + Quaternion.Euler(0, idleYaw + Mathf.Sin(now * 1.3f + lookSeed) * 75f, 0) * Vector3.forward;
                if (scanT <= 0)
                {
                    scanning = false;
                    if (searchLeft-- > 0 && SearchPoint(out var next)) { lastSeen = next; searching = true; }
                    else { lastSeen = null; alerted = searching = false; home = wander = pos; wanderT = 2f; pushAt = now + (4f + R * 6f) * Difficulty.P.huntAfter; }
                }
            }
        }
        else if (flanker && !flankDone && lastSeen.HasValue)
        {
            // swing wide round your side before engaging: head down and run, shoot only if he bumps into you
            Mode = State.Flank; bounding = true;
            if (!flankSet)
            {
                var toP = lastSeen.Value - pos; toP.y = 0; toP.Normalize();
                flankPos = lastSeen.Value + new Vector3(-toP.z, 0, toP.x) * 14f * flankSide - toP * 4f; flankSet = true;
            }
            goal = flankPos; speed = RunS;
            if (sees && distToPlayer < 14f) { canShoot = true; face = player.position; }
            if (Flat(pos, flankPos) < 2f) flankDone = true;
        }
        else
        {
            coverCheckT -= dt;
            var threat = lastSeen ?? (player ? player.position : pos);
            bool at = AtCover;
            if (now < contactUntil && sees && !at)
            {
                // contact: down on a knee where he stands and return fire (see Look) - then he moves
                Mode = State.Open; face = threat; canShoot = true; wantCrouch = distToPlayer > 8f && now >= standUntil; dashing = false;
            }
            else
            {
                bool tooClose = hasCover && Flat(cover.pos, threat) < 6f;
                bool need = hasCover ? coverCheckT <= 0 || tooClose : now >= coverRetryAt;
                // one moves, the others cover him: a planned change of position waits while a mate is up and running
                if (need && hasCover && !tooClose && at && mateMoving) { coverCheckT = 0.8f + R * 1.2f; need = false; }
                if (need)
                {
                    bool had = hasCover && !tooClose; var old = cover;
                    if (at) avoidPos = cover.pos;                                     // leaving a position: don't come straight back to it
                    hasCover = PickCover(threat, out cover);
                    if (hasCover) CoverMoves++;
                    else if (had) { cover = old; hasCover = true; }                   // nowhere better: stay put
                    // searching for cover costs a few dozen rays: when there is none, look again in 2 s, not every frame
                    coverCheckT = 6 + R * 4; coverRetryAt = now + 1.5f + R; peeking = false; exposedT = 0;
                    phaseT = (0.4f + R * 0.6f) * tempo; peeksLeft = 2 + Random.Range(0, 2);
                }
                if (hasCover)
                {
                    Mode = State.Cover; dashing = false;
                    bool tall = cover.top > 1.3f; float dc = Flat(pos, cover.pos);
                    if (dc > 0.7f && !peeking)
                    {
                        goal = cover.pos;
                        if (dc > 5f)
                        {
                            // a bound: up, run, down. Flat out if you can see him or he is under fire; no hip fire on the way
                            speed = sees || seenT < 2f || now < hurtUntil || supp > 0.3f ? SprintS : RunS; bounding = true;
                        }
                        else if (dc > 1.8f)
                        {
                            // the last metres he backs in facing you, snap-shooting if you're in view
                            speed = ApproachS; bounding = true;
                            if (seenT < 1.5f) { face = threat; canShoot = sees && distToPlayer < 30f; }
                        }
                        else { speed = CrouchS; wantCrouch = true; face = threat; }           // settles in low
                    }
                    else
                    {
                        phaseT -= dt * (peeking ? 1f : 1f / (1f + supp * 0.8f));          // rounds coming in: stays down a little longer
                        face = threat;
                        if (!peeking)
                        {
                            wantCrouch = true;
                            if (ammo < 10 && reloadT <= 0) reloadT = ReloadTime;
                            // a mate is up and moving: get rounds down now, don't wait out the pause
                            if (mateMoving && reloadT <= 0 && supp < 0.5f && phaseT > 0.35f) phaseT = 0.35f;
                            if (phaseT <= 0 && reloadT <= 0)
                            {
                                // not everyone up at the same moment: with half the others already firing he waits his turn
                                if (!mateMoving && matesPeek * 2 > matesCover) phaseT = 0.3f + R * 0.5f;
                                else StartPeek(threat, tall);
                            }
                            // spotted while hiding? Never shoot through cover while crouched — relocate to better cover instead!
                            if (sees) { exposedT += dt; if (exposedT > 0.9f && holdUntil <= 0) { avoidPos = cover.pos; hasCover = false; coverRetryAt = 0; exposedT = 0; } }
                            else exposedT = 0;
                        }
                        else
                        {
                            // peek: MUST physically step out past the building corner / car OR rise above concrete barrier before firing!
                            bool steppedOut = true;
                            if (peekSide != 0)
                            {
                                goal = peekPos; speed = tall ? TacticalS : CrouchS; wantCrouch = !tall;
                                steppedOut = Flat(pos, peekPos) < 0.45f;
                            }
                            else
                            {
                                wantCrouch = false; // stand up cleanly above concrete barrier / low cover while firing
                                steppedOut = crouchT < 0.28f;
                            }
                            canShoot = (sees || Suppressing) && steppedOut;
                            if (phaseT <= 0 || ammo <= 0 || reloadT > 0 || (!sees && !Suppressing && phaseT < 0.55f))
                            {
                                peeking = false; phaseT = (0.9f + R * 1.3f) * tempo;
                                if (peeksLeft <= 0) coverCheckT = 0;                         // you know this spot by now: shift
                            }
                        }
                    }
                }
                else
                {
                    // no cover around: kneel and fire, then a short dash to one side and forward, and down again -
                    // a moving target between bursts that keeps closing in; only right on top of you does he give
                    // a couple of steps, and those backwards with the rifle on you
                    Mode = State.Open;
                    var toP = threat - pos; toP.y = 0; float dP = toP.magnitude; toP /= Mathf.Max(dP, 0.01f);
                    openT -= dt * (dP < 7f ? 3f : 1f);
                    if (dashing)
                    {
                        goal = dashPos; speed = RunS; bounding = true;
                        if (Flat(pos, dashPos) < 0.8f || openT <= 0) { dashing = false; openT = (1.4f + R * 1.6f) * tempo; }
                    }
                    else
                    {
                        face = threat; canShoot = sees || Suppressing; wantCrouch = dP > 10f && !sees;      // never blind-fire through solid walls
                        if (roleBurst > 0 && dP > 8f) wantCrouch = true;
                        if (now < standUntil) wantCrouch = false;                     // the machine gunner fires from a knee, braced
                        if (ammo < 8 && !sees && reloadT <= 0) reloadT = ReloadTime;
                        if (openT <= 0 && reloadT <= 0 && !(mateMoving && dP > 9f))
                        {
                            if (R < 0.4f) strafeDir = -strafeDir;
                            var c = pos + new Vector3(-toP.z, 0, toP.x) * strafeDir * (4f + R * 3f) + toP * (dP > 16f ? 6f : dP < 6f ? -2.5f : R * 3f);
                            if (NavMesh.SamplePosition(c, out var dh, 1.5f, NavMesh.AllAreas) && !NavMesh.Raycast(pos, dh.position, out _, NavMesh.AllAreas))
                            { dashPos = dh.position; dashing = true; openT = 2.5f; }
                            else { strafeDir = -strafeDir; openT = 0.4f; }
                        }
                    }
                }
            }
            // you're hiding: flush you out with a grenade (not onto his own mates, and facing the way he throws)
            nadeCool -= dt;
            if (grenades > 0 && nadeCool <= 0 && !sees && seenT > 2.5f && seenT < 12f && lastSeen.HasValue)
            {
                float d = Flat(pos, lastSeen.Value);
                bool clear = Vector3.Angle(transform.forward, Vector3.ProjectOnPlane(lastSeen.Value - pos, Vector3.up)) < 50f;
                foreach (var o in All) if (o != this && Flat(o.transform.position, lastSeen.Value) < EnemyGrenade.Radius) clear = false;
                if (!clear) nadeCool = 0.5f;
                else if (d > 7f && d < 26f) { EnemyGrenade.Throw(Eye + transform.forward * 0.4f + Vector3.up * 0.15f, lastSeen.Value, cc); grenades--; nadeCool = 14f; GrenadesThrown++; }
            }
        }

        // never his back to you: when the way he has to go leads away from you and you have seen each other in the
        // last few seconds, he goes backwards / sideways at a backing pace, rifle on you, firing if he has the shot
        bool away2 = false;
        if (goal.HasValue && !face.HasValue && alerted && player && (sees || seenT < 4f))
        {
            var at = sees || !lastSeen.HasValue ? player.position : lastSeen.Value;
            var mv = OnNav && agent.desiredVelocity.sqrMagnitude > 0.1f ? agent.desiredVelocity : goal.Value - pos; mv.y = 0;
            var toT = at - pos; toT.y = 0;
            if (mv.sqrMagnitude > 0.01f && toT.sqrMagnitude > 1f)
            {
                away2 = Vector3.Dot(mv.normalized, toT.normalized) < (backing ? -0.05f : -0.25f);
                if (away2) { face = at; speed = Mathf.Min(speed, BackS); canShoot |= sees && distToPlayer < 35f; }
            }
        }
        backing = away2;
        if (!sees && mateTgt && !entering && Mode != State.Evade)
        {
            face = mateTgt.transform.position; canShoot = true; weaponUp = true;
            if (speed > TacticalS) speed = TacticalS;                 // he does not sprint past a man who is shooting at him
        }

        bool launching = now < launchUntil && player && !entering;
        if (launching) { face = player.position; canShoot = false; weaponUp = false; goal = null; speed = 0; }
        // stance: a round just cracked past - he gets small, unless he is running for it
        if (now < duckUntil && alerted && speed <= TacticalS + 0.1f) wantCrouch = true;
        if (launching) wantCrouch = false;                                              // he shows himself to fire it
        if (wantCrouch && speed > CrouchS) speed = CrouchS;
        if (Injured && hurtLayer >= 0 && speed > InjuredS) speed = InjuredS;           // wounded: he limps to cover, no faster
        crouchT = Mathf.MoveTowards(crouchT, wantCrouch ? 1 : 0, dt * 4f);

        // movement on the navigation map
        if (OnNav)
        {
            agent.isStopped = Time.time < staggerUntil;
            if (goal.HasValue)
            {
                agent.speed = speed;
                if ((goal.Value - goalSet).sqrMagnitude > 0.6f)
                {
                    goalSet = goal.Value;
                    if (NavMesh.SamplePosition(goal.Value, out var h, 2.5f, NavMesh.AllAreas)) agent.SetDestination(h.position);
                    else stuckT = 2f;
                }
                // stuck against something? give up on that goal
                bool stalled = !agent.pathPending && agent.remainingDistance > 1f && agent.velocity.magnitude < speed * 0.25f;
                stuckT = stalled ? stuckT + dt : Mathf.Max(0, stuckT - dt);
                if (stuckT > 1.2f)
                {
                    if (hasCover) { avoidPos = cover.pos; coverRetryAt = 0; }
                    hasCover = false; peeking = dashing = false; strafeDir *= -1; wanderT = 0; if (flankSet) flankDone = true;
                    if (searching && lastSeen.HasValue) lastSeen = pos;                  // can't get to that corner: look round from here
                    stuckT = 0; goalSet = new Vector3(1e6f, 0, 1e6f);
                }
            }
            else if (agent.hasPath) { agent.ResetPath(); goalSet = new Vector3(1e6f, 0, 1e6f); }
        }

        // facing: you when he's fighting, otherwise where he's going. Eased - quick in a fight, lazy on patrol -
        // because a snap turn is the first thing that gives a puppet away
        Vector3 dir = face.HasValue ? face.Value - pos : OnNav && agent.desiredVelocity.sqrMagnitude > 0.1f ? agent.desiredVelocity : transform.forward;
        dir.y = 0;
        float yaw = transform.eulerAngles.y;
        if (dir.sqrMagnitude > 0.01f && now >= staggerUntil)
        {
            bool fight = alerted && face.HasValue;
            yaw = Mathf.SmoothDampAngle(yaw, Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, ref yawVel, fight ? 0.11f : alerted ? 0.16f : goal.HasValue ? 0.2f : 0.4f, fight ? 540f : alerted ? 400f : goal.HasValue ? 300f : 120f, dt);
            transform.rotation = Quaternion.Euler(0, yaw, 0);
        }
        else yawVel = 0;

        // where the rifle points: at you if he sees you, else at the last place he knew
        hasAim = alerted && player && (sees || lastSeen.HasValue || mateTgt) && Mode != State.Evade;
        if (hasAim) { aimPoint = sees ? PlayerTarget : mateTgt ? mateTgt.transform.position + Vector3.up * 1.25f : lastSeen.Value + Vector3.up * 1.3f; hasAim = Flat(pos, aimPoint) > 2f; }
        raised = alerted && (canShoot || peeking || sees || weaponUp);
        aimErr = 180f;
        if (hasAim) { var to = aimPoint - pos; aimErr = Mathf.Abs(Mathf.DeltaAngle(yaw + twist, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg)); }
        curSpeed = goal.HasValue || entering ? speed : 0; sprinting = speed > 5.5f && goal.HasValue; wantCrouchNow = wantCrouch;
        // the check on all of the above: running from you with his back to you, in a fight, for half a second
        if (alerted && player && !entering && (sees || seenT < 4f))
        {
            var v = Vel; v.y = 0; var toP = player.position - pos; toP.y = 0;
            bool bad = v.sqrMagnitude > 2.25f && toP.sqrMagnitude > 1f && Vector3.Dot(v.normalized, toP.normalized) < -0.5f && Vector3.Dot(transform.forward, toP.normalized) < -0.5f;
            backT = bad ? backT + dt : 0;
            if (!bad) backCounted = false;
            else if (backT > 0.5f && !backCounted) { backCounted = true; BackTurns++; }
        }
        else backT = 0;
        Animate(dt, wantCrouch);
        Footsteps(dt);
        canShootDbg = canShoot; Shooting(dt, canShoot && now >= flinchUntil);
        if (flash && Time.time > flashOff && flash.gameObject.activeSelf) flash.gameObject.SetActive(false);
    }

    // a place to look next, a few metres from where he stands (the route there may go round a corner)
    bool SearchPoint(out Vector3 p)
    {
        for (int i = 0; i < 4; i++)
        {
            var r = Random.insideUnitCircle.normalized * (6f + R * 6f);
            if (NavMesh.SamplePosition(transform.position + new Vector3(r.x, 0, r.y), out var h, 2f, NavMesh.AllAreas) && Mathf.Abs(h.position.y - transform.position.y) < 1f) { p = h.position; return true; }
        }
        p = default; return false;
    }

    // out from behind cover. Tall cover (car, wall): step out past it - on the side that really has a view of you,
    // not always the same one. Low cover: mostly pop up over it, sometimes lean out round the end, still kneeling
    void StartPeek(Vector3 threat, bool tall)
    {
        peeking = true; peeksLeft--; phaseT = (1.75f + R * 1.25f) * tempo; peekSide = 0; settle = 0;
        if (!tall && R > 0.35f) return;
        int s = R < 0.5f ? -1 : 1; float reach = tall ? 1.45f : 1.05f;
        for (int k = 0; k < 2; k++, s = -s)
        {
            if (!NavMesh.SamplePosition(cover.pos + cover.side * reach * s, out var h, 0.55f, NavMesh.AllAreas) || NavMesh.Raycast(cover.pos, h.position, out _, NavMesh.AllAreas)) continue;
            if (FirstHit(h.position + Vector3.up * (tall ? 1.55f : 1.15f), threat + Vector3.up * 1.35f, out _, true)) continue;      // no view from there
            peekPos = h.position; peekSide = s; return;
        }
        if (tall) { peekPos = cover.pos + cover.side * reach * flankSide; peekSide = flankSide; }      // step fully clear of corner
    }

    // like the web game: pick ONE movement set (crouch-walk / walk / run / sprint) and play it at exactly the speed
    // he moves, so the feet stay planted; the 8 directions blend inside the set. The set follows what he MEANS to
    // do, not the speed of the moment, so getting going and pulling up never flicker walk-run-walk; below half a
    // clip's pace the blend slides towards the idle (shorter steps) instead of the feet skating.
    void Animate(float dt, bool wantCrouch)
    {
        if (!anim) return;
        var v = Vel; v.y = 0; float sp = v.magnitude;
        raiseW = Mathf.Lerp(raiseW, raised && !sprinting ? 1 : 0, 1 - Mathf.Exp(-7 * dt));
        anim.SetFloat(RaiseP, raiseW);
        anim.SetBool(CrouchP, wantCrouch);
        float want = Mathf.Max(curSpeed, sp);
        float clip = wantCrouch ? PlayerController.CrouchSpeed
                   : sprinting && sp > 4.2f ? PlayerController.SprintSpeed
                   : want > 3f ? PlayerController.RunSpeed : PlayerController.WalkSpeed;
        var local = transform.InverseTransformDirection(v);
        var dir2 = new Vector2(local.x, local.z); if (sp > 1e-3f) dir2 /= sp;
        var feed = dir2 * (clip * Mathf.Clamp01(sp / (clip * 0.5f)));
        anim.SetFloat(VelX, feed.x, 0.14f, dt);
        anim.SetFloat(VelZ, feed.y, 0.14f, dt);
        anim.SetFloat(AnimSpeed, sp > 0.2f ? Mathf.Clamp(sp / clip, 0.5f, 1.35f) : 1f, 0.1f, dt);
        Layers(dt, sp, sp > 1e-3f ? local.z / sp : 0f, wantCrouch);
    }

    // the flinch over his upper body fades out; the limp comes in as he walks, wounded and on his feet
    void Layers(float dt, float sp, float forward, bool crouch)
    {
        if (flinchLayer >= 0) { flinchW = Mathf.MoveTowards(flinchW, 0f, dt / flinchFor); anim.SetLayerWeight(flinchLayer, Mathf.SmoothStep(0f, 0.9f, flinchW)); }
        if (hurtLayer >= 0)
        {
            bool limp = Injured && !crouch && sp > 0.12f;
            if (limp && !injuredCounted) { injuredCounted = true; InjuredSeen++; }
            hurtW = Mathf.MoveTowards(hurtW, limp ? Mathf.Clamp01(sp / 0.25f) * Mathf.Clamp01(forward * 1.6f - 0.2f) : 0f, dt * 3f);     // walking forward only: sideways its legs would slide
            anim.SetLayerWeight(hurtLayer, hurtW);
            anim.SetFloat(HurtSpeedP, Mathf.Clamp(sp / InjuredPace, 0.8f, 2.8f));          // at his own pace: the planted foot stays put
        }
    }

    // ---------- held still for a probe's pictures (never in the game) ----------
    // he thinks nothing and goes nowhere, but aims at probeAim, holds the rifle with both hands (the left on the
    // handguard by its IK, as in a fight), crouches if told, and walks at probeWalk (local m/s; moved along if probeMove)
    [HideInInspector] public bool probeStill, probeCrouch, probeMove; [HideInInspector] public Vector3 probeAim; [HideInInspector] public Vector2 probeWalk;
    public float HurtWeight => hurtW; public float FlinchWeight => flinchW;
    public Transform ProbeGripL => gripL; public Transform ProbeRifle => rifle;
    public float ProbeLean => leanA; public bool ProbePeeking => peeking && peekSide != 0 && hasCover; public bool ProbeHasCover => hasCover; public float ProbeCrouch => crouchT;
    public static bool ProbeWhy, ProbeLeanSkip; public static string BlockWhy = "";      // (ProbeLeanSkip: the lean out of cover left off for a frame, to measure it against the frame beside it)
    float standUntil;
    bool canShootDbg; public static int SuppressHeld; public static string SuppressWhy = "";
    public string ProbeFire => $"may fire {canShootDbg}, has aim {hasAim}, {aimErr:F0} deg off, sights {settle:F2}, next shot in {shootT:F1} s, {ammo} rounds, reloading {reloadT:F1}, burst {burst}, unseen {seenT:F1} s, suppressing {Suppressing}, shots held for a wall {BlockedWallShots}, suppressing rounds held {SuppressHeld} ({SuppressWhy})";
    public string ProbeState => $"{Mode}{(sees ? "+sees" : "")}{(mateTgt ? "+mate" : "")}{(hasCover ? "+cover" : "")}{(peeking ? "+peek" : "")}";
    void ProbeStill(float dt)
    {
        raised = Time.time >= launchUntil; hasAim = true; aimPoint = probeAim; sprinting = false;
        crouchT = Mathf.MoveTowards(crouchT, probeCrouch ? 1 : 0, dt * 4f);
        raiseW = Mathf.Lerp(raiseW, raised ? 1 : 0, 1 - Mathf.Exp(-7 * dt));
        float sp = probeWalk.magnitude;
        if (probeMove && sp > 0) transform.position += transform.TransformDirection(new Vector3(probeWalk.x, 0, probeWalk.y)) * dt;
        if (!anim) return;
        anim.SetFloat(RaiseP, raiseW); anim.SetBool(CrouchP, probeCrouch);
        float clip = probeCrouch ? PlayerController.CrouchSpeed : sp > 3f ? PlayerController.RunSpeed : PlayerController.WalkSpeed;
        var feed = sp > 1e-3f ? probeWalk / sp * (clip * Mathf.Clamp01(sp / (clip * 0.5f))) : Vector2.zero;
        anim.SetFloat(VelX, feed.x, 0.14f, dt); anim.SetFloat(VelZ, feed.y, 0.14f, dt);
        anim.SetFloat(AnimSpeed, sp > 0.2f ? Mathf.Clamp(sp / clip, 0.5f, 1.35f) : 1f, 0.1f, dt);
        Layers(dt, sp, sp > 1e-3f ? probeWalk.y / sp : 0f, probeCrouch);
    }

    void Footsteps(float dt)
    {
        float sp = Vel.magnitude; if (sp < 0.5f) return;
        stepDist += sp * dt;
        float stride = sp > 3.5f ? 1.5f : sp > 2f ? 1.1f : 0.75f;
        if (stepDist < stride) return;
        stepDist = 0;
        CombatAudio.Footstep(transform.position, sp, Crouched);
    }

    // fire discipline: react, bring the rifle on, let the sights settle, a short burst (single aimed shots at
    // range, longer bursts close in), then a pause to find you again before the next
    void Shooting(float dt, bool canShoot)
    {
        shootT -= dt;
        bool moving = Vel.sqrMagnitude > 0.25f;
        bool onTarget = canShoot && hasAim && aimErr < (moving ? 20f : 9f);
        settle = onTarget ? Mathf.Min(moving ? 0.6f : 1f, settle + dt / SettleTime) : Mathf.Max(0, settle - dt * 3f);
        if (!canShoot) burst = 0;                                                          // lost the picture: the next burst starts afresh
        if (!onTarget || ammo <= 0 || reloadT > 0 || shootT > 0 || !player) return;
        if (Time.time - (sees || !mateTgt ? firstSeen : mateSeenAt) < react) return;       // reaction time
        if (burst <= 0)
        {
            if (settle < 0.45f) return;                                                    // sights not on yet
            burst = distToPlayer > 38f ? 1 + Random.Range(0, 2) : distToPlayer > 20f ? 2 + Random.Range(0, 2) : 3 + Random.Range(0, 3);
            burst = roleSingle ? 1 : Mathf.Max(1, burst + Difficulty.P.burst + roleBurst);
            burstShot = 0;
        }
        burst--; burstShot++;
        if (burst > 0) shootT = 0.1f;
        else
        {
            // re-acquire: quicker close in, slower at range and when he is being shot at
            shootT = (0.4f + R * 0.65f) * tempo * roleTempo * Mathf.Lerp(0.65f, 1.3f, Mathf.InverseLerp(10f, 40f, distToPlayer)) * (1f + supp * 0.8f) * (1f + BattleSupport.Lull * 1.6f);     // after the air strikes: shaken, sparing, intermittent
            settle *= 0.5f;
        }
        if (--ammo <= 0) { reloadT = ReloadTime; burst = 0; }
        int firedBefore = ShotsFired; Fire(); bool fired = ShotsFired > firedBefore;      // (a shot held for a wall is not a round: he used to 'move after two rounds' having fired none)
        // the marksman does not fire a third round from the same place: on a roof he goes down behind the edge and
        // comes up after a while; on the ground he changes his cover
        if (roleSingle && sees && fired && ++roleShots >= 2)
        {
            roleShots = 0; MarksmanShifts++; peeking = false; duckUntil = Time.time + 0.8f + R * 0.6f;
            if (posted) phaseT = (1.6f + R * 1.8f) * tempo;
            else { phaseT = (0.9f + R) * tempo; if (hasCover) { avoidPos = cover.pos; coverCheckT = 0; } else openT = 0; }     // (in the open: off to one side at once)
        }
    }

    // The belt-fed gun on the place you went behind: rounds into your cover (and into you, if you put your head out
    // into them) while the riflemen move. Never with his muzzle in a wall, never into a wall right in front of him.
    void FireSuppress()
    {
        var dp = Difficulty.P; var from = muzzle ? muzzle.position : Eye; var at = lastSeen.Value + Vector3.up * 1.0f;
        Vector3 myChest = transform.position + Vector3.up * (1.18f - 0.36f * crouchT);
        float len = Vector3.Distance(from, at);
        bool clipped = FirstHit(myChest, from, out var ch, true) && !ch.collider.name.StartsWith("Pane ");
        bool walled = FirstHitSkip(from, at, null, out var bh) && bh.distance < Mathf.Min(len * 0.6f, len - 5f);
        if (clipped || len < 6f || walled)
        { SuppressHeld++; SuppressWhy = clipped ? "muzzle in a wall" : len < 6f ? "under 6 m" : $"{bh.collider.name} {bh.distance:F1} m along {len:F1}"; ammo = Mathf.Min(Mag, ammo + 1); burst = 0; if (peeking) { peeking = false; phaseT = 0.5f; } return; }
        var end = at + new Vector3((R - 0.5f) * 2.4f, (R - 0.4f) * 1.2f, (R - 0.5f) * 2.4f) * Mathf.Lerp(0.5f, 1.2f, len / 50f) * dp.missSpread;
        var dir = (end - from).normalized; var stop = from + dir * 200f; bool onHim = false;
        if (FirstHitSkip(from, stop, null, out var h))
        {
            stop = h.point;
            if (player && h.collider.transform.IsChildOf(player)) onHim = true;
            else { var sq = h.collider.GetComponentInParent<SquadMateAI>(); if (sq && !sq.IsDown) sq.TakeDamage(Mathf.Lerp(dp.damageMin, dp.damageMax, R)); else if (CarDamage.Hit(h, dir, false) == CarDamage.None) CombatFx.Impact(h, dir); }
        }
        SuppressShots++; ShotsFired++;
        CombatFx.Tracer(from, stop, false, true); CombatFx.Muzzle(from, dir, false, false);
        if (flash) { flash.gameObject.SetActive(true); flashOff = Time.time + 0.075f; }
        recoil = 1f; hitVP -= 0.6f;
        CombatAudio.Shot(CombatAudio.Pkm, from, false, true);
        TacticalHud.RegisterGunfire(from, onHim, !onHim);
        if (onHim && ph) { ph.Damage(Mathf.Lerp(dp.damageMin, dp.damageMax, R) * roleDamage, transform.position); if (!ph.invulnerable && !ph.Dead) CombatFx.PlayerHit(transform.position); }
        else if (player) CombatAudio.BulletPass(from, stop);
    }

    // chance that a round fired now hits you
    float HitChance()
    {
        float c = Mathf.Lerp(AccNear, AccFar, Mathf.InverseLerp(10f, 60f, distToPlayer));
        c *= Mathf.Lerp(0.55f, 1f, settle);                                                 // snap shot vs. aimed shot
        c *= 1f - 0.1f * Mathf.Min(burstShot - 1, 4);                                       // the muzzle climbs through the burst
        if (Vel.sqrMagnitude > 0.25f) c *= 0.45f; else if (crouchT > 0.5f) c *= 1.15f;   // on the move / steady on a knee
        c *= 1f - 0.6f * supp;                                                              // your rounds are cracking past him
        if (Time.time < hurtUntil) c *= 0.7f;                                               // he has just been hit
        if (pc)
        {
            if (pc.Speed > 0.5f) c *= pc.Sprinting ? 0.5f : 0.7f;
            var pcc = player.GetComponent<CharacterController>();
            if (pcc && !pcc.isGrounded) c *= 0.6f;
            if (pc.crouch) c *= 0.65f;
        }
        return Mathf.Min(0.9f, c * Difficulty.P.accuracy * roleAccuracy);
    }

    // Strict mutual line-of-sight helper: returns true ONLY if a ray from 'a' to 'b' reaches 'b' through REAL OPEN AIR
    // or transparent civilian car glass (Pane *). NEVER passes through opaque building walls, painted facade windows,
    // black kit windows (Detail_KitDark), closed doors, or solid cover!
    // Uses Physics.queriesHitBackfaces = true via FirstHitSkip so single-sided walls block from INSIDE as well as OUTSIDE!
    bool ClearLineAllowGlass(Vector3 a, Vector3 b)
    {
        Vector3 d = b - a; float len = d.magnitude; if (len < 0.1f) return true;
        Vector3 dn = d / len;
        Vector3 o = a; float rem = len; Collider skipGlass = null;
        for (int pass = 0; pass < 4; pass++)
        {
            if (!FirstHitSkip(o, o + dn * rem, skipGlass, out var h)) return true;
            if (player && h.collider.transform.IsChildOf(player)) return true;
            if (h.collider.GetComponentInParent<SquadMateAI>()) { rem -= h.distance + 0.12f; if (rem <= 0.15f) return true; o = h.point + dn * 0.12f; continue; }
            if (h.collider.GetComponentInParent<EnemyAI>()) { rem -= h.distance + 0.12f; if (rem <= 0.15f) return true; o = h.point + dn * 0.12f; continue; }
            // ONLY real transparent car glass panes (Pane *) are see-through; ALL building walls & painted facades are 100% SOLID!
            if (h.collider.name.StartsWith("Pane "))
            {
                skipGlass = h.collider;
                rem -= h.distance + 0.12f;
                if (rem <= 0.18f) return true;
                o = h.point + dn * 0.12f;
                continue;
            }
            return false; // solid wall, kit facade, black window, closed door, concrete barrier, roof, floor, or car steel blocks visibility!
        }
        return false;
    }

    // BI-DIRECTIONAL check: BOTH a->b AND b->a must be clear with backface hits enabled.
    // Makes it mathematically impossible for any single-sided or double-sided wall to let an enemy see or shoot through it!
    public bool ClearLineBothWays(Vector3 a, Vector3 b) => ClearLineAllowGlass(a, b) && ClearLineAllowGlass(b, a);

    SquadMateAI mateTgt; bool mateWas; float mateLookAt, mateSeenAt;

    // a round at a man of the player's squad: the same rifle, tracer, sound and chances as a round at the player
    void FireAtMate()
    {
        var m = mateTgt; if (!m || m.IsDown) return;
        var from = muzzle ? muzzle.position : Eye; var target = m.transform.position + Vector3.up * 1.2f;
        if (!ClearLineBothWays(from, target)) { BlockedWallShots++; ammo = Mathf.Min(Mag, ammo + 1); mateTgt = null; return; }
        VerifiedClearShots++; ShotsFired++; MateShots++;
        var dp = Difficulty.P; float dist = Vector3.Distance(from, target);
        float c = Mathf.Lerp(AccNear, AccFar, Mathf.InverseLerp(10f, 60f, dist)) * Mathf.Lerp(0.55f, 1f, settle) * (1f - 0.1f * Mathf.Min(burstShot - 1, 4)) * (1f - 0.6f * supp);
        if (Vel.sqrMagnitude > 0.25f) c *= 0.45f; else if (crouchT > 0.5f) c *= 1.15f;
        bool hit = R < Mathf.Min(0.9f, c * dp.accuracy);
        float wide = Mathf.Lerp(0.6f, 1.4f, dist / 50f) * dp.missSpread;
        var end = hit ? target : target + new Vector3((R - 0.5f) * 2.5f, (R - 0.3f) * 1.5f, (R - 0.5f) * 2.5f) * wide;
        var dir = (end - from).normalized; var stop = from + dir * 200f;
        // His body is a trigger, which a ray does not meet: a round that was on him and met nothing nearer has hit him.
        bool met = FirstHitSkip(from, stop, null, out var h);
        if (hit && (!met || h.distance > dist - 0.4f)) { stop = target; MateHits++; m.TakeDamage(Mathf.Lerp(dp.damageMin, dp.damageMax, R)); }
        else if (met)
        {
            stop = h.point;
            var sq = h.collider.GetComponentInParent<SquadMateAI>();
            if (sq && !sq.IsDown) sq.TakeDamage(Mathf.Lerp(dp.damageMin, dp.damageMax, R));
            else if (!(player && h.collider.transform.IsChildOf(player)) && CarDamage.Hit(h, dir, false) == CarDamage.None) CombatFx.Impact(h, dir);
        }
        CombatFx.Tracer(from, stop, false, true);
        CombatFx.Muzzle(from, dir, false, false);
        CombatAudio.Shot(0, from, false);
        if (flash) { flash.gameObject.SetActive(true); flashOff = Time.time + 0.06f; }
        recoil = 1f;
    }

    void Fire()
    {
        if (!sees && mateTgt) { FireAtMate(); return; }
        if (!sees && Suppressing) { FireSuppress(); return; }
        if (!sees || !player) return;
        var dp = Difficulty.P;
        var from = muzzle ? muzzle.position : Eye;
        var cam = Camera.main;
        Vector3 pEye = cam ? cam.transform.position : PlayerTarget;
        // ABSOLUTE RADICAL ANTI-WALL-SHOOTING GATE:
        // 1. Rifle muzzle must NOT be clipped through a wall (clear from chest to muzzle in BOTH directions).
        // 2. BOTH directions (muzzle <-> player camera) must be 100% clear of ALL solid walls/kit facades/black windows.
        // 3. BOTH directions (enemy head <-> player camera) AND (upper chest <-> player camera) must be clear so the player ALWAYS visibly sees the shooter's body!
        Vector3 myHead = transform.position + Vector3.up * (1.62f - 0.52f * crouchT);
        Vector3 myShoulder = transform.position + Vector3.up * (1.38f - 0.44f * crouchT);
        Vector3 myChest = transform.position + Vector3.up * (1.18f - 0.36f * crouchT);
        bool muzzleClipped = FirstHit(myChest, from, out var clipH, true) && !clipH.collider.name.StartsWith("Pane ");
        bool mutualVisible = !muzzleClipped
            && ClearLineBothWays(from, pEye)
            && ClearLineBothWays(myHead, pEye)
            && ClearLineBothWays(myShoulder, pEye);
        if (!mutualVisible)
        {
            // Blocked by wall/cover/backface: abort shot cleanly — ZERO ghost bullets through walls!
            BlockedWallShots++;
            if (ProbeWhy)
            {
                string B(Vector3 a, Vector3 b) => FirstHitSkip(a, b, null, out var bh) ? $"{bh.collider.name}<{(bh.collider.transform.parent ? bh.collider.transform.parent.name : "-")}> at {bh.distance:F1} m" : "nothing";
                BlockWhy = muzzleClipped ? $"chest to muzzle meets {clipH.collider.name}" : $"muzzle to camera {B(from, pEye)} / back {B(pEye, from)}; head to camera {B(myHead, pEye)} / back {B(pEye, myHead)}; shoulder {B(myShoulder, pEye)} / back {B(pEye, myShoulder)}; camera {Vector3.Distance(pEye, PlayerTarget):F1} m from his chest";
            }
            ammo = Mathf.Min(Mag, ammo + 1);
            if (++blockedShotStreak >= 2)
            {
                blockedShotStreak = 0;
                if (!hasCover && crouchT > 0.5f) standUntil = Time.time + 6f;       // on a knee in the open with a balustrade or a kerb in front of his muzzle: he gets up to fire over it
                if (hasCover) { avoidPos = cover.pos; hasCover = false; peeking = false; coverCheckT = 0f; coverRetryAt = 0f; }
                else if (peeking) { peeking = false; phaseT = 0.4f; }
            }
            return;
        }
        blockedShotStreak = 0;
        VerifiedClearShots++;
        ShotsFired++;
        var target = PlayerTarget;
        bool hit = R < HitChance();
        float wide = Mathf.Lerp(0.6f, 1.4f, distToPlayer / 50f) * dp.missSpread;        // misses spread with range
        var end = hit ? target : target + new Vector3((R - 0.5f) * 2.5f, (R - 0.3f) * 1.5f, (R - 0.5f) * 2.5f) * wide;
        var dir = (end - from).normalized;
        // the round flies on until it meets something — penetrating car glass & building windows to hit anyone behind them
        var stop = from + dir * 200f;
        Vector3 rayO = from; float remDist = 200f; Collider skipCarBody = null;
        bool confirmedHit = false;
        for (int pass = 0; pass < 3; pass++)
        {
            if (!FirstHitSkip(rayO, rayO + dir * remDist, skipCarBody, out var h)) break;
            stop = h.point;
            if (player && h.collider.transform.IsChildOf(player))
            {
                confirmedHit = true;
                break;
            }
            var sq = h.collider.GetComponentInParent<SquadMateAI>();
            if (sq && !sq.IsDown) { sq.TakeDamage(Mathf.Lerp(dp.damageMin, dp.damageMax, R)); break; }
            int carRes = CarDamage.Hit(h, dir, false);
            if (carRes == CarDamage.Glass && h.collider.name.StartsWith("Pane "))
            {
                // Round pierces transparent car window glass ONLY (never opaque painted building facades!)
                skipCarBody = h.collider;
                remDist -= h.distance + 0.12f;
                if (remDist <= 0.5f) break;
                rayO = h.point + dir * 0.12f;
                continue;
            }
            if (carRes == CarDamage.Interior)
            {
                // Pierced interior seat/dashboard: can still exit far window if close
                remDist -= h.distance + 0.18f;
                if (remDist <= 0.5f) break;
                rayO = h.point + dir * 0.18f;
                continue;
            }
            if (!confirmedHit && carRes != CarDamage.Lamp) CombatFx.Impact(h, dir);
            break;
        }
        CombatFx.Tracer(from, stop, false, true);
        CombatFx.Muzzle(from, dir, false, false);
        if (flash) { flash.gameObject.SetActive(true); flashOff = Time.time + 0.075f; }
        recoil = 1f; hitVP -= 0.6f;
        CombatAudio.Shot(roleBurst > 0 ? CombatAudio.Pkm : CombatAudio.Ak, from, false, !sees);                  // delayed by distance, a dull thump from far off or behind a wall
        // Check if this enemy bullet passed close to the player for Call of Duty directional threat arcs + compass red ping
        bool nearMiss = false;
        if (!confirmedHit && player)
        {
            Vector3 pHead = player.position + Vector3.up * 1.35f;
            Vector3 seg = stop - from; float segLen = seg.magnitude;
            if (segLen > 1f)
            {
                float proj = Mathf.Clamp(Vector3.Dot(pHead - from, seg / segLen), 0f, segLen);
                Vector3 closest = from + (seg / segLen) * proj;
                nearMiss = Vector3.Distance(closest, pHead) < 5.5f;
            }
        }
        TacticalHud.RegisterGunfire(from, confirmedHit, nearMiss);
        if (confirmedHit && ph) { ph.Damage(Mathf.Lerp(dp.damageMin, dp.damageMax, R) * roleDamage, transform.position); if (!ph.invulnerable && !ph.Dead) CombatFx.PlayerHit(transform.position); }
        else if (player) CombatAudio.BulletPass(from, stop);        // a near miss cracks past on the side it went
    }

    bool FirstHitSkip(Vector3 a, Vector3 b, Collider skip, out RaycastHit best)
    {
        best = default; float bd = float.MaxValue; bool any = false;
        Vector3 d = b - a; float len = d.magnitude; if (len < 1e-4f) return false;
        bool prevBF = Physics.queriesHitBackfaces;
        Physics.queriesHitBackfaces = true;
        try
        {
            foreach (var h in Physics.RaycastAll(a, d / len, len, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (h.collider == skip || h.collider.transform.IsChildOf(transform)) continue;
                if (h.distance < bd) { bd = h.distance; best = h; any = true; }
            }
        }
        finally { Physics.queriesHitBackfaces = prevBF; }
        return any;
    }

    // ---------- layered on top of the motion capture (as in the web game) ----------
    // the spine bends to look up / down at you (more when the rifle is up), flinches when hit, kicks with
    // each shot; the rifle stays in the right hand as the clip holds it; the left hand is put on the handguard
    void LateUpdate()
    {
        if (dead || !rifle) return;
        float dt = Mathf.Max(Time.deltaTime, 1e-4f);
        hitVP += (-140f * hitP - 13f * hitVP) * dt; hitP += hitVP * dt;
        hitVR += (-140f * hitR - 13f * hitVR) * dt; hitR += hitVR * dt;
        recoil = Mathf.Max(0, recoil - dt * 10f);
        // aim pitch (radians, up = positive) and torso twist (degrees): both eased, so the rifle swings on to you
        // instead of jumping, and the shoulders turn to you before the feet catch up
        float wantPitch = 0, wantTwist = 0;
        if (hasAim)
        {
            var d = aimPoint - Eye; float hd = new Vector2(d.x, d.z).magnitude;
            wantPitch = Mathf.Atan2(d.y, Mathf.Max(hd, 0.1f)) * (0.35f + 0.65f * raiseW);
            float off = Mathf.DeltaAngle(transform.eulerAngles.y, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
            if (!sprinting && raiseW > 0.3f && Mathf.Abs(off) < 110f) wantTwist = Mathf.Clamp(off, -TwistMax, TwistMax) * raiseW;   // behind him: don't wring the spine
        }
        float ease = 1 - Mathf.Exp(-11 * dt);
        aimPitch = Mathf.Lerp(aimPitch, wantPitch, ease); twist = Mathf.Lerp(twist, wantTwist, ease);
        if (spine != null && spine.Length > 0)
        {
            // out of tall cover he leans to the side he has stepped to (his head stays level); into the launcher on his shoulder
            float wantLean = 0f;
            if (peeking && peekSide != 0 && hasCover && cover.top > 1.3f && !sprinting) wantLean = (Vector3.Dot(cover.side * peekSide, transform.right) >= 0 ? 1f : -1f) * 9f;
            leanA = Mathf.Lerp(leanA, wantLean, 1 - Mathf.Exp(-7 * dt));
            launchW = Mathf.MoveTowards(launchW, Time.time < launchUntil ? 1f : 0f, dt * 3.2f);
            float down = ((-aimPitch + hitP * 0.5f - recoil * 0.04f) * Mathf.Rad2Deg + launchW * 5f) / spine.Length;
            float roll = ((-hitR * 0.5f) * Mathf.Rad2Deg - (ProbeLeanSkip ? 0f : leanA)) / spine.Length, turn = twist / spine.Length;
            foreach (var b in spine)
            {
                b.rotation = Quaternion.AngleAxis(turn, Vector3.up) * b.rotation;
                b.rotation = Quaternion.AngleAxis(down, transform.right) * b.rotation;
                b.rotation = Quaternion.AngleAxis(roll, transform.forward) * b.rotation;
            }
        }
        if (headB && Mathf.Abs(leanA) > 0.05f && !ProbeLeanSkip) headB.rotation = Quaternion.AngleAxis(leanA * 0.7f, transform.forward) * headB.rotation;
        // He breathes, and his eyes go over the street (the hero's own TacticalBreath): in full while he stands watch,
        // a heaving chest and a still head in a fight, faster after a run. On watch his head turns further than his
        // body - a look held one way, then the other; how far and how often goes with the level.
        if (spine != null && spine.Length > 0)
        {
            float pace = Mathf.Clamp01(curSpeed / 5f); breathT += dt * Mathf.Lerp(1f, 1.6f, alerted ? Mathf.Max(0.35f, pace) : pace);
            var bs = TacticalBreath.Evaluate(breathT, lookSeed, 0f, alerted ? 0.1f : 1f);
            TacticalBreath.ApplyToUpperBody(transform, spine[0], spine.Length > 1 ? spine[1] : null, spine.Length > 2 ? spine[2] : null, shLB, shRB, neckB, headB, bs,
                                            (alerted ? 1.25f : 1f) * (sprinting ? 0.5f : 1f), raiseW > 0.3f ? 0.45f : 1f);
            int lv = (int)Difficulty.Current; float wantScan = 0f;
            if (!alerted && !sprinting && headB)
            {
                float t = breathT * (lv >= 3 ? 1.7f : lv == 2 ? 1.35f : lv == 1 ? 1.1f : 0.9f);
                float raw = 0.68f * Mathf.Sin(t * 0.61f + lookSeed * 2.81f) + 0.32f * Mathf.Sin(t * 0.29f + lookSeed * 5.17f + 1.9f);
                wantScan = Mathf.Sign(raw) * Mathf.Pow(Mathf.Abs(raw), 0.55f) * (lv <= 0 ? 26f : lv == 1 ? 36f : lv == 2 ? 46f : 54f);
            }
            headScan = Mathf.Lerp(headScan, wantScan, 1 - Mathf.Exp(-5 * dt));
            if (Mathf.Abs(headScan) > 0.05f && headB)
            {
                if (neckB) neckB.rotation = Quaternion.AngleAxis(headScan * 0.4f, Vector3.up) * neckB.rotation;
                headB.rotation = Quaternion.AngleAxis(headScan * 0.6f, Vector3.up) * headB.rotation;
            }
        }
        // the launcher: from his back to his right shoulder for the shot, pointing at you, and back again
        if (tube)
        {
            if (!tubeHomeSet) { tubeHomeSet = true; tubeHomeP = tube.localPosition; tubeHomeR = tube.localRotation; }
            tube.localPosition = tubeHomeP; tube.localRotation = tubeHomeR;
            if (launchW > 0.001f && armRB)
            {
                float w = Mathf.SmoothStep(0, 1, launchW);
                var to = (player ? player.position + Vector3.up * 1.0f : transform.position + transform.forward * 10f) - (transform.position + Vector3.up * 1.5f);
                var rot = Quaternion.LookRotation(Vector3.Slerp(transform.forward, to.normalized, 0.9f), Vector3.up);
                var on = armRB.position + Vector3.up * 0.075f - rot * RpgModel.Shoulder;
                tube.SetPositionAndRotation(Vector3.Lerp(tube.position, on, w), Quaternion.Slerp(tube.rotation, rot, w));
            }
        }
        // rifle: the calibrated hold, tilted while reloading, pushed back by recoil
        rifle.localPosition = rifleLocalPos; rifle.localRotation = rifleLocalRot;
        float rl = reloadT > 0 ? 1f - reloadT / ReloadTime : -1f;
        float tilt = rl >= 0 ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0f, 0.15f, rl)) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.85f, 1f, rl))) : 0;
        if (tilt > 0) rifle.rotation = Quaternion.AngleAxis(34f * tilt, rifle.forward) * Quaternion.AngleAxis(-14f * tilt, rifle.right) * rifle.rotation;
        if (recoil > 0) rifle.position -= rifle.forward * 0.05f * recoil;
        // left hand: on the handguard, down to the vest pouch mid-reload; free while sprinting (it lets go and
        // takes hold again over a fifth of a second, it doesn't teleport)
        ikW = Mathf.MoveTowards(ikW, sprinting ? 0 : 1, dt * 5f);
        if (gripL && armL && foreL && handL && ikW > 0.01f)
        {
            var target = Vector3.Lerp(handL.position, gripL.position, Mathf.SmoothStep(0, 1, ikW));
            if (rl >= 0 && spine != null && spine.Length > 0)
            {
                var pouch = spine[spine.Length - 1].position - transform.right * 0.1f - transform.up * 0.15f + transform.forward * 0.15f;
                float away = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.2f, 0.4f, rl)) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.7f, 0.9f, rl)));
                target = Vector3.Lerp(target, pouch, away);
            }
            if (tube && launchW > 0.001f) target = Vector3.Lerp(target, tube.position + tube.rotation * RpgModel.GripL, Mathf.SmoothStep(0, 1, launchW));    // under the tube
            TwoBoneIK(armL, foreL, handL, target, -transform.right * 0.6f - Vector3.up - transform.forward * 0.2f);
        }
        if (flash && flash.gameObject.activeSelf && Camera.main) flash.rotation = Quaternion.LookRotation(flash.position - Camera.main.transform.position) * Quaternion.Euler(0, 0, R * 360f);
    }

    static void TwoBoneIK(Transform a, Transform b, Transform c, Vector3 target, Vector3 pole)
    {
        Vector3 pa = a.position, pb = b.position, pc = c.position;
        float l1 = (pb - pa).magnitude, l2 = (pc - pb).magnitude;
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

    // ---------- getting hit / dying ----------
    public override void Hit(float dmg, Vector3 point, Vector3 dir)
    {
        if (dead) return;
        bool head = point.y > transform.position.y + (Crouched ? 0.95f : 1.5f);
        health -= dmg * (head ? 2.5f : 1f);
        onHit?.Invoke(this);
        CombatFx.Impact(Surface.Flesh, point, -dir, dir, dmg > 100f);     // red mist and the thud of the hit
        HitFeedback.EnemyHit(point, dir, head, health <= 0);              // his voice, blood on what is behind him
        if (health <= 0) { Die(dir, head, point, dmg); return; }
        float now = Time.time;
        if (flinchLayer >= 0 && !blastHit)
        {
            // the round's blow over his upper body: the head snapped back by one past his face, the body by the rest
            string fl = head ? (Random.value < 0.5f ? "Face_Punch_Reaction" : "Face_Punch_Reaction_2") : "Hit_Reaction";
            anim.CrossFadeInFixedTime(fl, 0.05f, flinchLayer, head ? 0.15f : 0.05f); flinchW = 1f; flinchFor = head ? 0.8f : 0.65f; Flinches++;
        }
        staggerUntil = now + 0.35f; flinchUntil = now + 0.55f; hurtUntil = now + 4f; supp = Mathf.Min(1, supp + 0.5f);
        var ld = transform.InverseTransformDirection(new Vector3(dir.x, 0, dir.z).normalized);           // flinch away from the shot
        hitVP += ld.z * 7f; hitVR += ld.x * 7f;
        if (player) { alerted = true; if (!sees) Known(player.position); if (seenT > 3f) { firstSeen = now; react = 0.35f * Difficulty.P.react; } }
        if (peeking) { peeking = false; phaseT = (1.2f + R * 1.5f) * tempo; }                         // hit while up: straight back down
        else if (AtCover) { avoidPos = cover.pos; hasCover = false; coverRetryAt = 0; }               // hit while hiding: this cover doesn't work
        else { coverCheckT = 0; coverRetryAt = 0; contactUntil = 0; }                                 // caught in the open: find cover now
    }

    /// <summary>Caught in a blast (a rocket, a grenade, a shell, a car bomb): hurt by it, and if it kills him, thrown
    /// by it - the ragdoll at once, away from `centre` and up.</summary>
    public void HitByBlast(float dmg, Vector3 centre)
    {
        if (dead) return;
        blastHit = true; blastFrom = centre;
        var dir = transform.position + Vector3.up - centre; if (dir.sqrMagnitude < 1e-4f) dir = Vector3.up;
        Hit(dmg, transform.position + Vector3.up, dir.normalized);
        blastHit = false;
    }

    void Die(Vector3 dir, bool head) => Die(dir, head, transform.position + Vector3.up * 1.2f, 30f);
    void Die(Vector3 dir, bool head, Vector3 point, float dmg)
    {
        dead = true; All.Remove(this);
        if (agent) agent.enabled = false;
        if (cc) cc.enabled = false;
        CombatAudio.BodyFall(transform.position);
        HitFeedback.EnemyDied(transform.position, dir, head);
        if (flash) flash.gameObject.SetActive(false);
        if (rifle) { rifle.localPosition = rifleLocalPos; rifle.localRotation = rifleLocalRot; }
        var moving = Vel; moving.y = 0;
        if (anim)
        {
            anim.SetFloat(VelX, 0); anim.SetFloat(VelZ, 0);
            if (flinchLayer >= 0) anim.SetLayerWeight(flinchLayer, 0); if (hurtLayer >= 0) anim.SetLayerWeight(hurtLayer, 0);
            LastDeathClip = blastHit ? "BeHit_FlyUp_inplace" : DeathClip(dir, head, point);
            anim.CrossFade(LastDeathClip, blastHit ? 0.05f : 0.1f);
        }
        if (ph) { ph.AddKill(head); StageStats.Kill(transform.position, head, ph.transform); }
        // a moment of the fall as the clip plays it (he crumples, he is thrown), then the body under physics
        var rag = EnemyRagdoll.For(gameObject);
        if (rag)
        {
            RagdollDeaths++;
            Vector3 impulse, inherit;
            if (blastHit)
            {
                BlastDeaths++;
                var away = transform.position - blastFrom; away.y = 0; away = away.sqrMagnitude > 1e-4f ? away.normalized : -transform.forward;
                float k = Mathf.Clamp(dmg / 120f, 0.5f, 1.6f);
                inherit = away * 3.2f * k + Vector3.up * 2.4f * k + moving * 0.5f;
                impulse = away * 25f * k;
                point = transform.position + Vector3.up * 1.1f;
            }
            else
            {
                inherit = moving * 0.8f;
                impulse = new Vector3(dir.x, Mathf.Clamp(dir.y, -0.2f, 0.2f), dir.z).normalized * Mathf.Clamp(28f + dmg * 0.12f, 28f, 55f);
            }
            rag.Track(); rag.Thrown = blastHit;
            rag.ActivateAfter(blastHit ? 0.1f : 0.28f + Random.value * 0.17f, impulse, point, inherit, () => DropRifle(rag));
        }
        Destroy(gameObject, 14f);
    }

    // the rifle out of his hand as he goes down: its own weight, its own fall, still with him when he is still
    void DropRifle(EnemyRagdoll rag)
    {
        if (!rifle || !rifle.gameObject.activeInHierarchy || rag == null) return;
        // already let go as a pickup (WeaponPickups.DropRifle: its own collider and body, the G key's): it is left to
        // that, only kept from catching on his limbs
        var had = rifle.GetComponent<Rigidbody>();
        if (had || !rifle.IsChildOf(transform))
        {
            foreach (var pc2 in rifle.GetComponentsInChildren<Collider>()) foreach (var c in rag.Colliders) if (c) Physics.IgnoreCollision(c, pc2);
            return;
        }
        var b = new Bounds(rifle.position, Vector3.zero); bool any = false;
        foreach (var r in rifle.GetComponentsInChildren<Renderer>()) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
        rifle.SetParent(transform, true);
        var box = new GameObject("rifle collider") { layer = 2 }; box.transform.SetParent(rifle, false);
        var bc = box.AddComponent<BoxCollider>(); box.transform.rotation = rifle.rotation;
        var ls = rifle.lossyScale; box.transform.localScale = new Vector3(1f / Mathf.Max(1e-5f, ls.x), 1f / Mathf.Max(1e-5f, ls.y), 1f / Mathf.Max(1e-5f, ls.z));
        box.transform.position = b.center; bc.size = new Vector3(0.07f, 0.2f, Mathf.Clamp(b.size.magnitude * 0.8f, 0.6f, 1.0f));
        var rb = rifle.gameObject.AddComponent<Rigidbody>(); if (!rb) return; rb.mass = 3.6f; rb.linearDamping = 0.1f; rb.angularDamping = 0.6f; rb.maxDepenetrationVelocity = 2f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        foreach (var c in rag.Colliders) if (c) Physics.IgnoreCollision(c, bc);
        if (rag.Hips) { var hb = rag.Hips.GetComponent<Rigidbody>(); if (hb) rb.linearVelocity = hb.linearVelocity; }
        rag.AddLoose(rb);
    }

    // the way he goes down by where the round came from and where it struck; the Meshy deaths where the enemy's
    // controller has them (EnemyMoves), two or three ways each so no two men fall alike
    string DeathClip(Vector3 dir, bool head, Vector3 point)
    {
        if (Crouched) return "death crouching headshot front";
        var ld = transform.InverseTransformDirection(new Vector3(dir.x, 0, dir.z));
        bool meshy = anim && anim.HasState(0, Animator.StringToHash("dying_backwards"));
        float r = Random.value;
        if (Mathf.Abs(ld.x) > Mathf.Abs(ld.z)) return meshy && r < 0.5f ? "Dead" : "death from right";
        if (ld.z > 0) return head ? "death from back headshot" : "death from the back";      // shot from behind
        if (!meshy) return head ? "death from front headshot" : "death from the front";
        bool belly = point.y < transform.position.y + 1.12f;
        if (head) return r < 0.5f ? "Dead" : "death from front headshot";
        if (belly) return r < 0.6f ? "Fall_Dead_from_Abdominal_Injury" : "dying_backwards";
        return r < 0.55f ? "dying_backwards" : r < 0.8f ? "death from the front" : "Fall_Dead_from_Abdominal_Injury";
    }

    // ---------- generated sounds and effects ----------
    static Texture2D FlashTexture(int n)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            var d = new Vector2(x - n / 2f + 0.5f, y - n / 2f + 0.5f) / (n / 2f); float r = d.magnitude, a = Mathf.Atan2(d.y, d.x);
            float star = Mathf.Pow(Mathf.Abs(Mathf.Cos(a * 2.5f)), 12) * Mathf.Clamp01(1 - r);
            float al = Mathf.Clamp01(Mathf.Clamp01(1 - r * 1.8f) + star);
            t.SetPixel(x, y, new Color(1f, Mathf.Lerp(0.55f, 0.95f, Mathf.Clamp01(1 - r * 2)), Mathf.Lerp(0.2f, 0.7f, Mathf.Clamp01(1 - r * 2.5f)), al));
        }
        t.Apply(); return t;
    }
}

// Hand grenade thrown by an enemy: lobbed at where he last saw you, bounces, goes off after 2.4-3 s.
// Hurts you if you are within 7 m and nothing solid is between you; shakes the camera from further away.
public class EnemyGrenade : MonoBehaviour
{
    public const float Radius = 7f;
    static readonly List<EnemyGrenade> live = new();
    float fuse, lastBounce;

    public static Transform Near(Vector3 p, float r)
    {
        foreach (var g in live) if (g && Vector3.Distance(g.transform.position, p) < r) return g.transform;
        return null;
    }

    public static void Throw(Vector3 from, Vector3 to, Collider thrower)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere); go.name = "Grenade"; go.layer = 2;
        go.transform.position = from; go.transform.localScale = Vector3.one * 0.12f;
        var mr = go.GetComponent<MeshRenderer>(); mr.material = Rp.Lit("Grenade", new Color(0.24f, 0.27f, 0.17f));
        if (thrower) Physics.IgnoreCollision(go.GetComponent<Collider>(), thrower);
        var rb = go.AddComponent<Rigidbody>(); rb.mass = 0.4f; rb.linearDamping = 0.05f; rb.angularDamping = 0.5f; rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        float d = Vector3.Distance(new Vector3(from.x, 0, from.z), new Vector3(to.x, 0, to.z));
        float t = Mathf.Clamp(d / 11f, 0.7f, 1.7f);
        var target = to + Vector3.up * 0.1f;
        rb.linearVelocity = (target - from) / t - 0.5f * Physics.gravity * t;
        rb.angularVelocity = Random.insideUnitSphere * 10f;
        var g = go.AddComponent<EnemyGrenade>(); g.fuse = 2.4f + Random.value * 0.6f;
        live.Add(g);
    }

    void Update()
    {
        fuse -= Time.deltaTime;
        if (fuse <= 0) Explode();
    }

    // the clink of it landing and rolling: the warning you get
    void OnCollisionEnter(Collision c)
    {
        if (Time.time - lastBounce < 0.12f || c.relativeVelocity.magnitude < 0.8f) return;
        lastBounce = Time.time;
        CombatAudio.GrenadeBounce(transform.position, c.relativeVelocity.magnitude / 6f);
    }

    void Explode()
    {
        live.Remove(this);
        var p = transform.position;
        CombatAudio.Explosion(p);       // crack, boom and debris; rings in your ears if it is close
        CombatFx.Explosion(p);          // flash, fireball, smoke, earth, dust ring, and the camera shake by distance
        var pc = FindFirstObjectByType<PlayerController>();
        if (pc)
        {
            var chest = pc.transform.position + Vector3.up * 1.1f; float d = Vector3.Distance(p, chest);
            bool shielded = false;
            foreach (var h in Physics.RaycastAll(p + Vector3.up * 0.3f, (chest - p).normalized, d, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (!h.collider.transform.IsChildOf(pc.transform) && !h.collider.GetComponentInParent<EnemyAI>()) { shielded = true; break; }
            var hp = pc.GetComponent<PlayerHealth>();
            if (d < Radius && !shielded && hp) hp.Damage(95f * Mathf.Pow(1 - d / Radius, 1.3f), p);
        }
        Destroy(gameObject);
    }
}
