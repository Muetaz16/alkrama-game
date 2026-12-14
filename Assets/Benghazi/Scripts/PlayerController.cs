using UnityEngine;
using UnityEngine.InputSystem;

// Third-person shooter movement, tuned to feel like the web prototype (main.js):
// the soldier always faces where the camera looks (strafe / backpedal with the 8-way mocap),
// jog 4.2 m/s, Shift = sprint 7.5 (forward only), double-tap Shift = tactical sprint 9.5,
// aiming 2.4, crouch 2.3, prone 1.0 (Z). Momentum eases toward the wanted speed (accel 11, decel 14).
// Above the sprint clip's own speed the animator plays faster so the feet stay planted.
[RequireComponent(typeof(CharacterController))]
public class PlayerController : MonoBehaviour
{
    // clip speeds (m/s) the blend tree is laid out with
    public const float WalkSpeed = 1.92f, RunSpeed = 4.8f, SprintSpeed = 7.2f, CrouchSpeed = 2.04f;
    // movement speeds (from the web game)
    public const float JogSpeed = 4.2f, SprintMove = 7.0f, TacticalMove = 9.5f, AimMove = 1.8f, CombatMove = 2.2f, CrouchMove = 2.04f, CrouchAimMove = 1.6f, ProneMove = 1.0f, ProneAimMove = 0.45f;
    public float accel = 11f, decel = 14f, airControl = 1.5f, jumpHeight = 1.1f, gravity = -22f, turnSpeed = 900f;

    [HideInInspector] public float yaw;          // look direction, set by the camera
    [HideInInspector] public bool combatHold;    // on the sights or the trigger (WeaponController): the body squares up to the aim
    [HideInInspector] public Vector2 moveInput;  // -1..1, from keyboard/stick (or AutoTest)
    [HideInInspector] public bool sprint, walk, crouch, prone, jumpPressed, aiming;
    // how much the stance steadies the rifle: standing 1, kneeling 0.7, prone 0.4 (sway, recoil and spread scale with it)
    public float Unsteady => prone ? (Urban ? 0.55f : 0.4f) : crouch ? 0.7f : 1f;

    // ---------- the body's shape for each stance, and urban prone (owner's V2 brief, M5) ----------
    // The capsule followed none of the stances: lying down he was still 1.8 m tall, so he could not lie under a table and
    // his lying body was as big a target as his standing one. Now: standing and kneeling as the prefab has it (1.8 m),
    // lying on his front 0.62 m, rolled on to his side 0.30 m.
    // Urban prone (the low-aperture shot - under a car's sills, a half-open garage door, a table): lying down, Q or E
    // rolls him on to that side, 78 deg (the brief's 70-85), the rifle with him, so the bore and his eye come down to
    // 26 cm (the brief's 24-28) and go under the sills. His view tilts only 14 deg (12-16: a 78-degree horizon is
    // unplayable); the view-model rifle takes the other 64 deg. He does not crawl rolled; he can turn on the spot.
    // Getting up - or rolling back on to his front - first asks for room over him (a ball cast up through the body he is
    // getting into, and an overlap test): under the car or the table he stays where he is.
    public const float ProneH = 0.62f, ProneR = 0.30f, UrbanH = 0.30f, UrbanR = 0.15f, RollTime = 0.45f;
    public const float UrbanBodyRoll = 78f, UrbanCamRoll = 14f, UrbanEye = 0.26f;
    /// <summary>The side he is rolled towards: -1 his left side down (Q), +1 his right (E), 0 on his front.</summary>
    public int UrbanSide { get; private set; }
    /// <summary>0 on his front .. 1 fully on his side (eased over RollTime).</summary>
    public float UrbanT { get; private set; }
    public bool Urban => prone && UrbanT > 0.5f;
    /// <summary>When a getting-up or a roll back was refused for want of room over him (for the HUD and the probe).</summary>
    public float StandBlockedAt { get; private set; } = -10f;
    public static int StandRefused;
    float standH = 1.8f, standR = 0.35f, baseY = 0.02f; int bodyMask = ~0;
    [HideInInspector] public float leanInput;      // -1 left (Q) .. +1 right (E): peek round a corner
    public float Lean { get; private set; }
    /// <summary>His head bone (the camera fades him out when it comes in this close).</summary>
    public Transform Head { get { if (!headBone) { var an = GetComponentInChildren<Animator>(); if (an && an.isHuman) headBone = an.GetBoneTransform(HumanBodyBones.Head); } return headBone; } }
    Transform headBone;
    public bool externalInput;                   // AutoTest / touch controls drive the inputs
    [HideInInspector] public bool frozen;        // dead: no moving until the respawn
    [HideInInspector] public float combatUntil;  // kept for the weapon (sprint-to-fire)

    // Water. He walks in until it is up to his chest, then he is afloat and swims: a steady front crawl,
    // faster with the sprint key; the rifle goes on his back (WeaponController). Wading slows him first.
    public const float WaterLevel = -0.22f, SwimDepth = 1.22f, StandDepth = 1.05f, SwimSpeed = 1.7f, SwimSprint = 2.7f, FloatDepth = 1.47f;
    static readonly int SwimmerId = Shader.PropertyToID("_Swimmer");
    public bool Swimming { get; private set; }
    public float WaterDepth { get; private set; }  // water above his feet, metres
    public float SwimPhase { get; private set; }   // radians, one stroke cycle (both arms) per 2 pi
    public float SwimBlend { get; private set; }   // 0 on his feet .. 1 swimming, eased
    public float Speed { get; private set; }
    public bool Sprinting { get; private set; }
    public bool Tactical { get; private set; }
    public float SprintLock { get; private set; }  // seconds until the gun is up after a sprint
    public float AccelForward { get; private set; }// for the start/stop camera lean
    public float Strafe { get; private set; }      // -1..1 sideways speed, for the camera roll
    public float LandDip { get; private set; }     // camera dip after a landing
    public float StepPhase { get; private set; }   // radians, two steps per locomotion cycle
    public float Twist { get; private set; }       // degrees the eyes are turned away from the feet (the torso takes it up)
    float bodyYaw; bool stepping;

    // ---------- the second set of moves (SoldierMoves.cs) and the weight he carries ----------
    public bool Vaulting { get; private set; }     // TacticalMechanics is carrying him over something
    public bool Sliding => slideT > 0;
    public float StanceBusy { get; private set; }  // seconds still to go getting down on to his front or up off it: no shooting
    public float Stamina { get; private set; } = 1f;   // 0..1: sprinting, jumping, vaulting and sliding spend it; spent, he cannot sprint
    public bool Exhausted { get; private set; }    // ran himself out: no sprint until he has his breath back (a third)
    public float GearKg { get; private set; } = RefKg;
    [HideInInspector] public float throwUntil;     // a grenade thrown lying down: his arm comes over until then
    // the kit he set out with weighs about this (PKM and 200 rounds, AK and six magazines, four frags, plates,
    // helmet, water, radio): the speeds above are for this load, a heavier one is slower and tires him sooner
    public const float RefKg = 36.7f, SlideTime = 0.85f;
    float slideT, slideCool, slideSpeed, staminaPause, turnAnim, actW, reloadClip = 3.3f, proneReloadClip = 6.4f;
    float vaultSince;
    Vector3 slideDir; bool crouchBefore, wasSprinting, wasProne, clipsRead;
    WeaponController weapon;

    static float KitKg()
    {
        if (HeroRoster.Unrestricted) return RefKg;                                   // the test harness: the reference load
        float kg = 14f;                                                              // plates and helmet, water, radio, first aid
        kg += HeroRoster.MachineGun switch { 1 => 13.0f, 2 => 15.9f, 3 => 18.5f, 4 => 14.2f, _ => 13.5f }; // all 5 GPMGs + 200 rounds
        kg += HeroRoster.SecondWeapon switch { 1 => 6.3f + 2.6f * Mathf.Max(0, HeroRoster.RpgRounds - 1), 2 => 2.6f + 1.5f, _ => GunFactory.RifleKitKg(GunFactory.Rifle, GunFactory.RifleStockOn) };      // (the rifle he chose and its stock, with six magazines)
        kg += HeroRoster.GrenadeCount * (HeroRoster.Grenade == 0 ? 0.6f : 0.45f) + 0.3f;   // grenades, knife
        return kg;
    }
    float KitSpeed => Mathf.Clamp(1f - (GearKg - RefKg) * 0.007f, 0.92f, 1.03f);
    float KitAccel => Mathf.Clamp(1f - (GearKg - RefKg) * 0.012f, 0.85f, 1.05f);
    float KitTire => Mathf.Clamp(1f + (GearKg - RefKg) * 0.03f, 0.85f, 1.4f);

    void Spend(float amount) { Stamina = Mathf.Max(0, Stamina - amount * KitTire); staminaPause = 0.9f; }

    /// <summary>TacticalMechanics starts a vault: the body goes over in the vault clip while it carries him across.</summary>
    public void BeginVault() { Vaulting = true; vaultSince = Time.time; stepping = false; slideT = 0; Spend(0.06f); if (anim) { anim.ResetTrigger(Jump); anim.SetTrigger(VaultId); } }
    public void EndVault(Vector3 carry) { Vaulting = false; velocity = carry; vy = -2f; }
    // "-legacygait" on the command line: the old leg animation (blend by raw speed, feet turn with every
    // glance), kept so the automated test can measure old against new in the same build
    public static readonly bool LegacyGait = System.Environment.CommandLine.Contains("-legacygait");
    // "-calgait": park the leg blend on one clip set and play it at the measured pace (Gait below). Off by
    // default: the foot-slip measure could confirm it for walking only, not for running, so until someone
    // has judged it by eye the legs blend the way they always did
    public static readonly bool CalibratedGait = System.Environment.CommandLine.Contains("-calgait");
    // "-gaitscale 0.9": multiplies the playback rate, for the test to find the rate at which the feet hold
    public static readonly float GaitScale = ArgFloat("-gaitscale", 1f);
    static float ArgFloat(string name, float fallback)
    {
        var a = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < a.Length - 1; i++)
            if (a[i] == name && float.TryParse(a[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)) return v;
        return fallback;
    }

    CharacterController cc;
    Animator anim;

    // ---------- never stuck ----------
    static readonly bool LegacyShove = System.Environment.CommandLine.Contains("-oldshove");
    const float MaxPushPerFrame = 0.035f;          // metres a frame the physics may push him out of an overlap
    /// <summary>Times he was found held fast and was put on free ground / times a push was slowed down (for the tests).</summary>
    public static int Freed, PushesLimited;
    float stuckT, freeCheckT; Vector3 lastFree; bool haveFree;
    static readonly Collider[] hits = new Collider[16];

    // is there something solid where his body would be, standing at p? (the ground and low kerbs do not count)
    bool Blocked(Vector3 p, float grow)
    {
        // (the body as the capsule now is: lying down it is 0.62 m or 0.30 m tall, and a test made at standing height found the
        //  table he lies under and put him out from under it)
        float r = cc.radius * grow, top = baseY + cc.height - cc.radius, lo = Mathf.Min(cc.stepOffset + r + 0.06f, top), hi = Mathf.Max(lo + 0.02f, top);
        int n = Physics.OverlapCapsuleNonAlloc(p + Vector3.up * lo, p + Vector3.up * hi, r, hits, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++) if (hits[i] && !hits[i].transform.IsChildOf(transform)) return true;
        return false;
    }

    // The watch: he is asking to move and is not moving. If his body is inside something, or shut in on every side,
    // he is stood on the nearest free ground - first choice the last place he stood free. Pressing against a wall is
    // neither of these, and nothing happens.
    void StayFree(Vector2 input, Vector3 wish, Vector3 deltaH, float intendLen, float dt)
    {
        if (frozen || Swimming) { stuckT = 0; return; }
        var pos = transform.position;
        freeCheckT -= dt;
        bool trying = input.sqrMagnitude > 0.2f && wish.sqrMagnitude > 0.25f;
        bool still = deltaH.magnitude < Mathf.Max(0.0004f, wish.magnitude * dt * 0.06f);
        if (!trying || !still)
        {
            stuckT = 0;
            if (freeCheckT <= 0 && cc.isGrounded) { freeCheckT = 0.2f; if (!Blocked(pos, 0.9f)) { lastFree = pos; haveFree = true; } }
            return;
        }
        stuckT += dt;
        if (stuckT < 0.3f) return;
        stuckT = 0;
        bool inside = Blocked(pos, 0.9f), shut = true;
        if (!inside)
            for (int k = 0; k < 8 && shut; k++)
                if (!Blocked(pos + Quaternion.Euler(0, k * 45f, 0) * Vector3.forward * 0.14f, 0.95f)) shut = false;
        if (!inside && !shut) return;                      // only leaning on a wall
        if (FreeGround(pos, out var to))
        {
            cc.enabled = false; transform.position = to; cc.enabled = true;
            velocity = Vector3.zero; vy = -2f; Freed++;
            Debug.Log($"[player] held fast at {pos:F1} ({(inside ? "inside an object" : "shut in")}): stood free at {to:F1}, {Vector3.Distance(pos, to):F2} m away");
        }
    }

    bool FreeGround(Vector3 pos, out Vector3 to)
    {
        // the way he came, if that is close
        if (haveFree && (lastFree - pos).sqrMagnitude < 3f * 3f && Mathf.Abs(lastFree.y - pos.y) < 1.2f && !Blocked(lastFree, 1.05f)) { to = lastFree; return true; }
        var back = haveFree ? lastFree - pos : -transform.forward; back.y = 0;
        float a0 = back.sqrMagnitude > 1e-4f ? Mathf.Atan2(back.x, back.z) * Mathf.Rad2Deg : 0f;
        foreach (float r in new[] { 0.25f, 0.45f, 0.7f, 1f, 1.4f, 1.9f, 2.6f })
            for (int k = 0; k < 12; k++)
            {
                // fanning out from the way he came
                float ang = a0 + (k % 2 == 0 ? 1 : -1) * ((k + 1) / 2) * 30f;
                var p = pos + Quaternion.Euler(0, ang, 0) * Vector3.forward * r;
                if (!Physics.Raycast(p + Vector3.up * 1.1f, Vector3.down, out var g, 2.6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                if (g.collider.transform.IsChildOf(transform) || Mathf.Abs(g.point.y - pos.y) > 0.9f || g.normal.y < 0.6f) continue;
                var q = g.point + Vector3.up * 0.03f;
                if (Blocked(q, 1.05f)) continue;
                to = q; return true;
            }
        to = pos; return false;
    }
    Vector3 velocity;        // horizontal, world space
    float vy, prevFwd, tacT, lastTap = -1, landVel;
    bool sprintHeldBefore, wasGrounded = true;
    float airT;                                    // how long nothing has been under his feet (for the animator)
    static readonly int VelX = Animator.StringToHash("VelX"), VelZ = Animator.StringToHash("VelZ"),
        Grounded = Animator.StringToHash("Grounded"), Crouch = Animator.StringToHash("Crouch"), Jump = Animator.StringToHash("Jump"),
        AnimSpeed = Animator.StringToHash("AnimSpeed"), ProneId = Animator.StringToHash("Prone"), SlideId = Animator.StringToHash("Slide"),
        VaultId = Animator.StringToHash("Vault"), TurnId = Animator.StringToHash("Turn"), FireId = Animator.StringToHash("Fire"),
        ReloadingId = Animator.StringToHash("Reloading"), ThrowingId = Animator.StringToHash("Throwing"), ActSpeedId = Animator.StringToHash("ActSpeed");

    void Awake()
    {
        cc = GetComponent<CharacterController>();
        cc.minMoveDistance = 0f;   // at high frame rates each step is under a millimetre; never drop it
        anim = GetComponentInChildren<Animator>();
        weapon = GetComponent<WeaponController>();
        yaw = bodyYaw = transform.eulerAngles.y;
        standH = cc.height; standR = cc.radius; baseY = cc.center.y - cc.height * 0.5f;
        bodyMask = 0; for (int l = 0; l < 32; l++) if (!Physics.GetIgnoreLayerCollision(gameObject.layer, l)) bodyMask |= 1 << l;
    }

    /// <summary>Is there room over him, where he lies, for a body h tall and r round? Only the space ABOVE the body he has now
    /// is asked about, up to the top of the one he is getting into: a ball the size of his body now cast straight up to that
    /// height, and an overlap test of that space as wide as the new body. (The whole new body was tested at first: rolled on
    /// his side in a hollow of the beach, the small capsule had settled into the sand and the bigger one's foot was in the
    /// ground round it - he could never roll back.)</summary>
    public bool RoomAbove(float h, float r)
    {
        var p = transform.position; float curTop = baseY + cc.height, top = baseY + h;
        RoomBlocker = "";
        if (top <= curTop + 0.01f) return true;
        var mid = p + Vector3.up * ((curTop + top) * 0.5f + 0.01f); var half = new Vector3(r * 0.9f, (top - curTop) * 0.5f, r * 0.9f);
        int n = Physics.OverlapBoxNonAlloc(mid, half, hits, Quaternion.Euler(0, bodyYaw, 0), bodyMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++) if (hits[i] && !hits[i].transform.IsChildOf(transform)) { RoomBlocker = $"{hits[i].name} (layer {LayerMask.LayerToName(hits[i].gameObject.layer)}, over him)"; return false; }
        float cr = cc.radius * 0.9f; var from = p + Vector3.up * (curTop - cc.radius);
        foreach (var h2 in Physics.SphereCastAll(from, cr, Vector3.up, top - curTop + 0.02f, bodyMask, QueryTriggerInteraction.Ignore))
            if (h2.collider && !h2.collider.transform.IsChildOf(transform) && h2.point.y > p.y + curTop - 0.02f) { RoomBlocker = $"{h2.collider.name} (layer {LayerMask.LayerToName(h2.collider.gameObject.layer)}, met going up at {h2.point.y - p.y:F2} m)"; return false; }
        return true;
    }
    public bool RoomToStand => RoomAbove(standH, standR);
    /// <summary>What the last refused room test met (for the probe).</summary>
    [System.NonSerialized] public string RoomBlocker = "";

    // the roll on to his side and back, and the room asked for before he leaves the ground
    void Stances(float dt)
    {
        int want = prone && !Swimming && !frozen && Mathf.Abs(leanInput) > 0.5f ? (int)Mathf.Sign(leanInput) : 0;
        bool gettingUp = wasProne && !prone && !Swimming && !frozen, leavingRoll = UrbanSide != 0 && want != UrbanSide && UrbanT > 0.5f;
        if (gettingUp || leavingRoll)
        {
            bool room = gettingUp ? RoomAbove(standH, standR) : RoomAbove(ProneH, ProneR);
            if (!room)
            {
                if (Time.time - StandBlockedAt > 1f) StandRefused++;
                StandBlockedAt = Time.time;
                if (gettingUp) { prone = true; crouch = false; sprint = false; }
                if (UrbanSide != 0) want = UrbanSide;          // stays on his side, under it
            }
        }
        if (UrbanSide == 0 && want != 0) UrbanSide = want;
        UrbanT = Mathf.MoveTowards(UrbanT, UrbanSide != 0 && want == UrbanSide ? 1f : 0f, dt / RollTime);
        if (UrbanT <= 0f) UrbanSide = 0;
        if (UrbanT > 0f && UrbanT < 1f) StanceBusy = Mathf.Max(StanceBusy, 0.1f);      // no shot in the middle of the roll
        // the capsule for the stance he is in
        float h = standH, r = standR;
        if (prone && !Swimming) { h = UrbanT > 0.5f ? UrbanH : ProneH; r = UrbanT > 0.5f ? UrbanR : ProneR; }
        if (!Mathf.Approximately(cc.height, h) || !Mathf.Approximately(cc.radius, r))
        { cc.radius = r; cc.height = h; cc.center = new Vector3(cc.center.x, baseY + h * 0.5f, cc.center.z); }
    }

    // The blend tree has a full set of clips laid out at walking pace, at running pace and (forwards) at
    // sprinting pace. Two things made the feet skate: half way between two sets the blended stride fits
    // neither, and the clips do not cover the ground their place in the tree says - measured on the rig
    // (AutoTest "clip pace": how fast the planted toe travels back under the body) a walk covers 1.82 m/s
    // where the tree has it at 1.92, a forward run 4.16 where the tree has 4.8, a sprint 6.37 for 7.2.
    // So the blend is parked on the nearest set and that set is played faster or slower by the ratio of the
    // body's real speed to the pace the clip really has: the planted foot then stays where it is put.
    // Returns the pace to feed the blend tree; rate = playback speed.
    static float Gait(float speed, Vector2 dir, bool crouched, out float rate)
    {
        rate = 1f;
        if (crouched) return speed < 0.5f ? speed : Mathf.Lerp(speed, CrouchSpeed, Mathf.InverseLerp(0.5f, 1.1f, speed));     // that state has no playback-speed control
        // measured paces, by direction of travel (dir is a unit vector in the body's frame: x right, y forward).
        // Measured again on the body from the owner's scan (AutoTest -gaitonly, "clip pace"): its strides are not the
        // old body's - a run forward 4.45 (was 4.16), sideways 3.89 (4.23), a sprint 6.14 (6.37)
        float f = Mathf.Max(0, dir.y), bk = Mathf.Max(0, -dir.y); f *= f; bk *= bk; float sd = dir.x * dir.x;
        float walk = 1.82f * f + 1.76f * bk + 1.72f * sd, run = 4.45f * f + 4.17f * bk + 3.89f * sd, sprint = 7.38f;     // sprint: the sprint clips sped up in the tree (UprightMoves) cover 7.38
        float g, real;
        if (speed < 0.6f) { g = speed; real = speed; }
        else if (speed < 1.2f) { float k = Mathf.InverseLerp(0.6f, 1.2f, speed); g = Mathf.Lerp(speed, WalkSpeed, k); real = Mathf.Lerp(speed, walk, k); }
        else if (speed < 2.6f) { g = WalkSpeed; real = walk; }
        else if (speed < 3.2f) { float k = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(2.6f, 3.2f, speed)); g = Mathf.Lerp(WalkSpeed, RunSpeed, k); real = Mathf.Lerp(walk, run, k); }
        else if (speed < 5.6f || dir.y < 0.5f) { g = RunSpeed; real = run; }                 // the sprint clips only exist going forwards
        else if (speed < 6.2f) { float k = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(5.6f, 6.2f, speed)); g = Mathf.Lerp(RunSpeed, SprintSpeed, k); real = Mathf.Lerp(run, sprint, k); }
        else { g = SprintSpeed; real = sprint; }
        rate = real < 0.3f ? 1f : Mathf.Clamp(speed / real * GaitScale, 0.5f, 1.7f);
        return g;
    }

    void Update()
    {
        if (GameStart.MenuOpen || Time.timeScale <= 0.0001f) return;
        if (!externalInput) ReadInput();
        if (frozen) { moveInput = Vector2.zero; sprint = false; jumpPressed = false; }
        // prone: a jump or a sprint gets you up first (to a knee, then standing), you cannot lean lying down
        if (prone && jumpPressed) { prone = false; crouch = true; jumpPressed = false; }
        if (prone && sprint && moveInput.y > 0.3f && !aiming) { prone = false; crouch = false; }
        if (prone) crouch = false;
        float dt = Mathf.Max(Time.deltaTime, 1e-4f);
        var input = Vector2.ClampMagnitude(moveInput, 1f);
        GearKg = KitKg();

        // over a wall: TacticalMechanics carries him, the vault clip plays; nothing else moves him meanwhile
        if (Vaulting && Time.time - vaultSince > TacticalMechanics.VaultTime + 0.8f) Vaulting = false;     // STRICT RULE 1: never left held by a vault
        if (Vaulting) { jumpPressed = false; vy = -2f; Animate(dt); return; }

        // getting down on to his front, or up off it, takes a moment (the clip runs 1.3 s): he hardly moves and
        // cannot shoot until he is down (or up)
        Stances(dt);
        if (prone != wasProne && !Swimming) StanceBusy = prone ? 0.9f : 0.8f;
        wasProne = prone;
        StanceBusy = Mathf.Max(0, StanceBusy - dt);

        // running slide: crouch at a sprint and he drops on to one hip and slides on, ending on a knee
        slideCool -= dt;
        // (the main hero's alone - CharacterRoster.CanAdvancedMoves; the others crouch where they stand. The test harness has every move)
        if (crouch && !crouchBefore && wasSprinting && cc.isGrounded && slideCool <= 0 && Stamina > 0.1f && !Swimming && !prone && (CharacterRoster.CanAdvancedMoves || HeroRoster.Unrestricted))
        {
            slideT = SlideTime; slideCool = SlideTime + 0.6f; slideSpeed = Mathf.Max(Speed, JogSpeed + 1f);
            slideDir = new Vector3(velocity.x, 0, velocity.z); slideDir = slideDir.sqrMagnitude > 0.01f ? slideDir.normalized : transform.forward;
            Spend(0.1f);
        }
        crouchBefore = crouch;
        if (slideT > 0)
        {
            slideT -= dt;
            if (jumpPressed) { slideT = 0; crouch = false; }       // jump out of it
            if (prone || Swimming || !cc.isGrounded) slideT = 0;
        }

        // the sea: afloat once it reaches the chest, on his feet again when the bottom comes back up
        WaterDepth = Mathf.Max(0, WaterLevel - transform.position.y);
        if (!Swimming && WaterDepth > SwimDepth && !frozen) { Swimming = true; crouch = prone = false; }
        else if (Swimming && (WaterDepth < StandDepth || frozen) && SeaBedWithin(StandDepth + 0.1f)) Swimming = false;
        SwimBlend = Mathf.MoveTowards(SwimBlend, Swimming ? 1 : 0, dt / 0.45f);
        var mid = transform.position + transform.forward * (0.1f * SwimBlend);        // swimming, his body lies out behind where he "stands"
        Shader.SetGlobalVector(SwimmerId, new Vector4(mid.x, mid.y, mid.z, Mathf.Clamp01(WaterDepth / 0.6f)));     // for the water round him (Water.shader)
        if (Swimming) { crouch = prone = false; jumpPressed = false; aiming = false; }
        // sprint: forward only, not while aiming; it stands you up from a crouch
        if (sprint && input.y > 0.3f && crouch && !aiming && !Sliding) crouch = false;
        bool sprinting = sprint && !aiming && input.y > 0.3f && !crouch && !prone && !Exhausted && !Sliding;
        // tactical sprint: double-tap Shift while sprinting
        if (sprint && !sprintHeldBefore) { if (Time.time - lastTap < 0.3f && sprinting) tacT = 6f; lastTap = Time.time; }
        sprintHeldBefore = sprint;
        if (!sprinting) tacT = 0; else tacT -= dt;
        bool tactical = tacT > 0;
        // stamina: a full sprint lasts about 11 s, a tactical sprint 4.5 s (less with a heavier load); it comes
        // back once he eases off, quickest down on a knee or lying, and the sights shake while he is blown
        if (sprinting && Speed > JogSpeed) Spend(dt / (tactical ? 4.5f : 11f));
        else if ((staminaPause -= dt) <= 0) Stamina = Mathf.Min(1f, Stamina + dt / (prone || crouch ? 5f : Speed > 3f ? 9f : 6.5f) / Mathf.Max(0.85f, KitTire));
        if (Stamina <= 0.01f) Exhausted = true; else if (Exhausted && Stamina > 0.33f) Exhausted = false;
        SprintLock = sprinting && Speed > 1 ? 0.22f : Mathf.Max(0, SprintLock - dt);
        if (sprinting) combatUntil = 0;

        // lean out from cover: not while sprinting; slower feet while leaning
        Lean = Mathf.MoveTowards(Lean, sprinting || prone ? 0 : Mathf.Clamp(leanInput, -1, 1), dt / 0.18f);
        float top = prone ? (aiming ? ProneAimMove : ProneMove) : crouch ? (aiming ? CrouchAimMove : CrouchMove) : aiming ? AimMove : tactical ? TacticalMove : sprinting ? SprintMove : walk ? WalkSpeed : CombatMove;      // owner, Dec 2026: short of running he goes at a steady, careful walk (it was a 4.2 m/s jog), slower still on the sights
        top *= 1f - 0.35f * Mathf.Abs(Lean);
        top *= KitSpeed;                                   // the load he carries
        if (StanceBusy > 0) top *= 0.2f;                   // on the way down or up
        if (UrbanT > 0f) top = 0f;                         // rolled on his side he does not crawl (he turns on the spot)
        if (Swimming) { top = sprint && input.y > 0.3f ? SwimSprint : SwimSpeed; if (input.y < -0.1f) top *= 0.55f; sprinting = false; tactical = false; }
        else if (WaterDepth > 0.35f) top *= Mathf.Lerp(1f, 0.45f, Mathf.InverseLerp(0.35f, SwimDepth, WaterDepth));     // wading: the deeper, the slower
        var wish = Quaternion.Euler(0, yaw, 0) * new Vector3(input.x, 0, input.y);
        if (wish.sqrMagnitude > 1e-4f) wish = wish.normalized * top * input.magnitude;
        float rate = Swimming ? (input.sqrMagnitude > 1e-4f ? 2.6f : 1.6f) : !cc.isGrounded ? airControl : (input.sqrMagnitude > 1e-4f ? accel : decel) * KitAccel;      // water: slow to get going, glides on
        if (slideT > 0)
        {
            // the slide carries him on the way he was running, slowing to a crouch-walk; he can only nudge it
            float k = 1f - slideT / SlideTime;
            wish = (slideDir + Quaternion.Euler(0, yaw, 0) * new Vector3(input.x, 0, 0) * 0.15f).normalized * Mathf.Lerp(slideSpeed, CrouchMove, k * k);
            rate = 18f;
        }
        velocity = Vector3.Lerp(velocity, wish, 1 - Mathf.Exp(-rate * dt));

        // gravity and jumping
        if (cc.isGrounded && vy < 0) vy = -2f;
        if (jumpPressed && cc.isGrounded && !crouch) { vy = Mathf.Sqrt(2f * -gravity * jumpHeight); anim?.SetTrigger(Jump); Spend(0.07f); }
        jumpPressed = false;
        vy += gravity * dt;
        if (Swimming)
        {
            // buoyancy: held with the shoulders at the surface, riding a little with each stroke
            float want = WaterLevel + SeaWaves.Surface(transform.position.x, transform.position.z) - FloatDepth + Mathf.Sin(SwimPhase * 2f) * 0.03f * Mathf.Clamp01(Speed);
            vy = Mathf.Clamp((want - transform.position.y) * 5f, -1.5f, 1.5f);
            SwimPhase += dt * Mathf.Lerp(2.2f, 6.2f, Mathf.Clamp01(Speed / SwimSprint));       // strokes follow the speed; treading water when still
        }
        var before = transform.position;
        var intendH = new Vector3(velocity.x, 0f, velocity.z) * dt;
        cc.Move((velocity + Vector3.up * vy) * dt);
        // STRICT RULE 1 (README, "Strict rules of the game"): the player is never left unable to move.
        // Where his capsule overlaps something (a wreck, a dumpster, a car that rolled on to him) the physics pushes
        // him out of it. That push is kept - it is what frees him - but only at a walking pace, so it can never
        // launch him. (It used to be cancelled and his old place restored, every frame: he stood frozen for good.)
        var deltaH = transform.position - before; deltaH.y = 0f;
        float intendLen = intendH.magnitude, allow = intendLen + MaxPushPerFrame;
        if (deltaH.magnitude > allow && LegacyShove)
        {
            // the old behaviour, kept only so the test can show that it freezes him ("-oldshove")
            cc.enabled = false; transform.position = new Vector3(before.x, transform.position.y, before.z); cc.enabled = true; velocity *= 0.15f;
        }
        else if (deltaH.magnitude > allow)
        {
            var kept = deltaH * (allow / deltaH.magnitude);
            cc.enabled = false;
            transform.position = new Vector3(before.x + kept.x, transform.position.y, before.z + kept.z);
            cc.enabled = true;
            deltaH = kept; PushesLimited++;
        }
        else
        {
            var moved = deltaH / dt;
            if (moved.magnitude < velocity.magnitude * 0.7f) velocity = Vector3.Lerp(velocity, moved, 0.5f);   // ran into a wall
        }
        if (!LegacyShove) StayFree(input, wish, deltaH, intendLen, dt);

        // landing: dip the camera by how hard we hit the ground
        if (cc.isGrounded && !wasGrounded && landVel < -3f) LandDip = Mathf.Max(-0.35f, landVel * 0.025f);
        LandDip = Mathf.Lerp(LandDip, 0, 1 - Mathf.Exp(-7 * dt));
        landVel = cc.velocity.y;
        wasGrounded = cc.isGrounded;

        // Facing. On the move the feet follow the eyes (the 8-way mocap does the strafing / backpedal). Standing
        // still a man does not spin on the spot with every glance: the head and torso turn first, and only
        // past about 50 degrees do the feet step round to square up again.
        // Lying down he cannot swing round: he shuffles round on his elbows, slowly, and only past 25 degrees.
        float offYaw = Mathf.DeltaAngle(bodyYaw, yaw);
        bool onTheMove = input.sqrMagnitude > 0.01f || velocity.sqrMagnitude > 0.25f || !cc.isGrounded || frozen;
        float cap = prone && !Swimming ? 80f : float.MaxValue, turnRate = 0;
        if (LegacyGait) bodyYaw = Mathf.MoveTowardsAngle(bodyYaw, yaw, turnSpeed * dt);
        else if (onTheMove) { stepping = false; bodyYaw = Mathf.MoveTowardsAngle(bodyYaw, yaw, Mathf.Min(cap, Mathf.Max(240f, Mathf.Abs(offYaw) * 14f)) * dt); }
        else
        {
            // on the aim or the trigger he squares up to the threat at once (owner, Dec 2026, the TPS-aim brief): past 12 deg the
            // feet step round, not past 50 as at ease - the chest and the gun are not left twisted on the hips
            if (Mathf.Abs(offYaw) > (prone ? 25f : combatHold ? 12f : 50f)) stepping = true;
            if (stepping)
            {
                // the feet (or elbows) step round in the turn-on-the-spot clip while the body comes round
                turnRate = Mathf.Min(cap, Mathf.Max(130f, Mathf.Abs(offYaw) * 4f));
                bodyYaw = Mathf.MoveTowardsAngle(bodyYaw, yaw, turnRate * dt);
                if (Mathf.Abs(Mathf.DeltaAngle(bodyYaw, yaw)) < 3f) stepping = false;
            }
        }
        turnAnim = Mathf.MoveTowards(turnAnim, stepping && !onTheMove ? Mathf.Sign(offYaw) : 0f, dt / 0.15f);
        Twist = Mathf.DeltaAngle(bodyYaw, yaw);
        transform.rotation = Quaternion.Euler(0, bodyYaw, 0);

        Speed = new Vector2(velocity.x, velocity.z).magnitude;
        Sprinting = !Swimming && sprinting && Speed > JogSpeed + 0.5f;
        wasSprinting = Sprinting;                          // crouching next frame starts a slide
        Tactical = tactical && Sprinting;
        var view = Quaternion.Inverse(Quaternion.Euler(0, yaw, 0)) * velocity;          // for the camera and the rifle: relative to the eyes
        AccelForward = Mathf.Lerp(AccelForward, (view.z - prevFwd) / dt, 1 - Mathf.Exp(-12 * dt));
        prevFwd = view.z;
        Strafe = view.x / SprintMove;
        Animate(dt, turnRate);
    }

    void Animate(float dt, float turnRate = 0)
    {
        if (!anim) return;
        if (!weapon) weapon = GetComponent<WeaponController>();
        if (!clipsRead && anim.runtimeAnimatorController)
        {
            clipsRead = true;
            foreach (var c in anim.runtimeAnimatorController.animationClips)
            { if (c.name == "reload") reloadClip = c.length; else if (c.name == "prone reload") proneReloadClip = c.length; }
        }
        var local = transform.InverseTransformDirection(velocity);                    // for the legs: relative to the feet
        bool lying = prone && !Swimming;
        // the blend tree tops out at the sprint clip's speed; beyond that play it faster
        float ground = new Vector2(local.x, local.z).magnitude;
        var dir = ground > 0.05f ? new Vector2(local.x, local.z) / ground : Vector2.zero;
        float pace = Gait(ground, dir, crouch || prone, out float animRate);
        if (LegacyGait || !CalibratedGait) { pace = Mathf.Min(ground, SprintSpeed); animRate = local.z > SprintSpeed ? local.z / SprintSpeed : 1f; }
        if (lying)
        {
            // crawling: forward or back (sideways he crawls forward, there is no sideways crawl), the clip at the pace he goes
            float z = Mathf.Abs(local.x) > Mathf.Abs(local.z) ? Mathf.Abs(local.x) : local.z;
            anim.SetFloat(VelX, 0f, 0.08f, dt);
            anim.SetFloat(VelZ, Mathf.Clamp(z, -ProneMove, ProneMove), 0.08f, dt);
            animRate = ground > 0.1f ? Mathf.Clamp(ground / ProneMove, 0.5f, 1.4f) : 1f;
        }
        else
        {
            anim.SetFloat(VelX, dir.x * pace, 0.08f, dt);
            anim.SetFloat(VelZ, dir.y * pace, 0.08f, dt);
        }
        // turning on the spot: each turn clip is a quarter turn, played at the pace the body comes round
        if (turnRate > 0) animRate = Mathf.Lerp(animRate, Mathf.Clamp(turnRate * (lying ? 1.2f : crouch ? 1.27f : 1f) / 90f, 0.6f, 2.2f), Mathf.Abs(turnAnim));
        anim.SetFloat(AnimSpeed, animRate, 0.1f, dt);
        anim.SetFloat(TurnId, turnAnim);
        // Running off a kerb or a pavement edge the capsule is off the ground for a frame or two: that is not a
        // fall, and it used to throw him into the jump-down clip mid-stride (the body jolted at every kerb). Only
        // a real drop - nothing under the feet for half a metre, for more than a moment - is a fall.
        if (cc.isGrounded || Vaulting || (vy <= 0.5f && GroundBelow(0.6f))) airT = 0;
        else airT += dt;
        anim.SetBool(Grounded, airT < 0.15f);
        anim.SetBool(Crouch, crouch && !prone);
        anim.SetBool(ProneId, lying);
        anim.SetBool(SlideId, Sliding);
        // lying still and firing, the shoulders take the kick
        anim.SetFloat(FireId, lying && ground < 0.2f && Time.time - WeaponController.LastShotTime < 0.18f ? 1f : 0f, 0.06f, dt);
        // the arms: a reload (fitted to the time the gun takes), or a grenade thrown lying down
        // (not the launcher's: the rifle's clip took his left hand to his belt for a magazine - owner, 11 Dec 2026; the round is
        //  drawn from the pack on his back and loaded at the muzzle by PlayerBodyPose.RpgReload)
        bool reloading = weapon && weapon.Reloading && !weapon.LauncherReloading && !Swimming && !Vaulting, throwing = lying && Time.time < throwUntil;
        anim.SetBool(ReloadingId, reloading); anim.SetBool(ThrowingId, throwing);
        if (throwing) anim.SetFloat(ActSpeedId, 1.5f);
        else if (reloading) anim.SetFloat(ActSpeedId, Mathf.Clamp((lying ? proneReloadClip : reloadClip) / Mathf.Max(0.5f, weapon.ReloadDuration), 0.4f, 2.5f));
        actW = Mathf.MoveTowards(actW, reloading || throwing ? 1f : 0f, dt / 0.2f);
        if (anim.layerCount > 1) anim.SetLayerWeight(1, actW);
        var st = anim.GetCurrentAnimatorStateInfo(0);
        StepPhase = (st.normalizedTime % 1f) * Mathf.PI * 2f;
    }

    // something solid (not his own body) within this far under his feet
    readonly RaycastHit[] groundHits = new RaycastHit[8];
    bool GroundBelow(float reach)
    {
        int n = Physics.RaycastNonAlloc(transform.position + Vector3.up * 0.1f, Vector3.down, groundHits, reach + 0.1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++) if (!groundHits[i].collider.transform.IsChildOf(transform)) return true;
        return false;
    }

    /// <summary>The arms are busy with a reload or a throw (the body pose leaves them to the clip).</summary>
    public bool ArmsBusy => actW > 0.05f;

    bool SeaBedWithin(float depth) => Physics.Raycast(new Vector3(transform.position.x, WaterLevel, transform.position.z), Vector3.down, depth + 0.3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

    void ReadInput()
    {
        var k = Keyboard.current; var g = Gamepad.current;
        var m = Vector2.zero;
        if (k != null)
        {
            if (k.wKey.isPressed) m.y += 1; if (k.sKey.isPressed) m.y -= 1;
            if (k.dKey.isPressed) m.x += 1; if (k.aKey.isPressed) m.x -= 1;
            sprint = k.leftShiftKey.isPressed;
            walk = k.leftCtrlKey.isPressed || k.leftAltKey.isPressed;
            if (k.cKey.wasPressedThisFrame) { if (prone) { prone = false; crouch = true; } else crouch = !crouch; }
            if (k.zKey.wasPressedThisFrame) { prone = !prone; if (prone) crouch = false; }
            // E is also the door key: standing at a door it works the door and does not lean him
            bool atDoor = BuildingDoor.Nearest(transform.position, 2.4f) != null;
            leanInput = (k.eKey.isPressed && !atDoor ? 1 : 0) - (k.qKey.isPressed ? 1 : 0);
            if (k.spaceKey.wasPressedThisFrame) { jumpPressed = true; crouch = false; }
        }
        if (g != null)
        {
            var s = g.leftStick.ReadValue(); if (s.sqrMagnitude > m.sqrMagnitude) m = s;
            sprint |= g.leftStickButton.isPressed;
            if (g.buttonEast.wasPressedThisFrame) crouch = !crouch;
            if (g.buttonSouth.wasPressedThisFrame) { jumpPressed = true; crouch = false; }
        }
        moveInput = m;
    }
}
