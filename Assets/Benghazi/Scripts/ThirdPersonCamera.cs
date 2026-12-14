using UnityEngine;
using UnityEngine.InputSystem;

// Player camera: first person by default (eye height, crouch lowers it), or over-the-shoulder.
// Mouse / right stick turn it, the player faces where it looks. Third person pulls in when a wall
// is between the camera and the soldier.
public class ThirdPersonCamera : MonoBehaviour
{
    /// <summary>A probe has the camera for its pictures.</summary>
    public static bool Hold;
    /// <summary>The eyes' height while the rifle rests on cover (TacticalMechanics), or below 0.</summary>
    public static float EyeOverride = -1f;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] static void ResetHold() { Hold = false; EyeOverride = -1f; }
    public PlayerController target;
    public Vector3 shoulder = new Vector3(0.55f, 1.6f, 0f);
    public float distance = 3.2f, mouseSensitivity = 0.12f, stickSensitivity = 160f;
    public float pitch = 8f, minPitch = -60f, maxPitch = 70f;
    public LayerMask collideWith = ~0;
    public bool externalInput;
    [HideInInspector] public Vector2 lookDelta;   // degrees, for AutoTest / touch

    [HideInInspector] public float yaw;
    [HideInInspector] public bool aimingFov;      // the weapon owns the field of view while aiming
    [HideInInspector] public float baseFov = 65f;
    public bool firstPerson = true;              // Call of Duty view: only the gun; V switches to over-the-shoulder
    public float eyeHeight = 1.62f, crouchEye = 1.08f, proneEye = 0.34f;
    /// <summary>The body's own movement in a grenade throw, seen through his eyes (GrenadeThrow): a degree or two of roll and dip.</summary>
    public static float ThrowRoll, ThrowPitch;
    float sprintFov, roll, startLean, eye = 1.62f, leanOff, leanRoll, turnRoll, urbanRoll, urbanEyeAt = 0.21f;
    /// <summary>Urban prone: the shoulder pivot this low over the ground in third person; the eye never lower than this over the ground in first.</summary>
    public const float UrbanPivot = 0.52f, MinEyeOverGround = 0.17f;
    /// <summary>For the probe: the first-person eye's height over the ground under it (-1 none found).</summary>
    public static float EyeOverGround = -1f;
    /// <summary>The view's tilt about its own axis from urban prone, degrees (for the probe).</summary>
    public float UrbanRollNow => urbanRoll;

    // ---------- over the shoulder (owner, Dec 2026, the third-person brief) ----------
    // One rig, eased between states each frame: looking round (the hero large, cut at the hips, two thirds of the
    // picture open on the far side), on the sights (in close over the firing shoulder: the gun side, the cheek on
    // the stock, the barrel to the reticle), crouched or at cover (the pivot down at his eyes), prone, running.
    // (not serialized: the scene saved by the build would keep the first numbers and never take a change here)
    [System.NonSerialized] public float exploreDist = 1.10f, exploreFov = 54f, exploreSide = 0.45f, exploreHeight = 1.33f;     // (owner's picture 2: head at 16 % from the top, cut at the hips, in the side third)
    [System.NonSerialized] public float aimDist = 0.85f, aimFov = 45f, aimSide = 0.55f, aimHeight = 1.52f;
    [System.NonSerialized] public float crouchHeight = 1.06f, crouchAimHeight = 1.00f, crouchAimSide = 0.62f, crouchAimDist = 1.30f, proneHeight = 0.46f, proneDist = 1.35f, sprintDist = 2.10f, sprintFovAdd = 6f;
    /// <summary>Set by the weapon each frame: how far on the sights (0..1), a scope on the gun, the gun on his left shoulder.</summary>
    [HideInInspector] public float tpAim; [HideInInspector] public bool tpScope, tpLeft;
    float tDist = 1.45f, tSide = 0.52f, tHeight = 1.35f, sideK = 1f, tpLeanOff, chestRoom = 1f; bool faded; Renderer[] fadeR;
    /// <summary>For the probe: the state the rig is easing to, and whether his head and kit are faded out (camera too close).</summary>
    public string TpState { get; private set; } = "";
    public bool Faded => faded;
    /// <summary>On the sights the pack on his back is faded out (it still casts its shadow): in over the shoulder it stood
    /// between the camera and the gun. Off for the probe's comparison.</summary>
    // (Dec 2026, swept with the probe: at 1.00 m, 0.46 out, his shoulder and the pack stood between the camera and the gun; at
    // 0.85 m, 0.55 out, 1.52 up the receiver, the cheek on the stock, the firing hand and the barrel to the target are seen)
    [System.NonSerialized] public bool fadePackOnSights = true;
    bool packFaded; Renderer[] packR;
    bool swapForWall; float swapCheckAt;
    // is there a wall close on that side of his chest (1 right, -1 left)?
    bool WallOn(Vector3 chest, float sideSign, Quaternion flat)
    {
        var p = chest + flat * new Vector3(sideSign * exploreSide, 0f, 0f);
        return Physics.SphereCast(chest, 0.15f, p - chest, out var h, Vector3.Distance(chest, p), collideWith, QueryTriggerInteraction.Ignore) && !h.collider.transform.IsChildOf(target.transform);
    }
    Vector3 followPos; float followVy; bool followSet;

    void Start()
    {
        if (target) yaw = target.yaw;
        // small street detail is not worth drawing far away: layer 20 = props (kerbs, rubble, poles), 21 = flat marks (cracks, paint)
        var c = GetComponent<Camera>();
        if (c) { var d = new float[32]; d[20] = 190f; d[21] = 110f; d[22] = 280f; /* 22 = building kit facades */ c.layerCullDistances = d; c.layerCullSpherical = true; }
        GraphicsQuality.ApplyCameraSettings();
        if (!externalInput && !GameStart.MenuOpen && Application.isFocused) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
    }

    // ---------- the first menus: a fighter on watch ----------
    // Behind the title the soldier is not a statue. He has just fired and is doing what trained men do after it:
    // rifle still up and gripped, muzzle a little under the line of sight so the eyes see over the sights, he works
    // the ground in sectors - a look, a hold of two or three seconds while the eyes search it, the next sector -
    // head and muzzle moving together, the shoulders rising and falling with slow, controlled breaths.
    // Only on the first menus (until the first mission); the pause menu keeps the frozen battle as it is.
    [HideInInspector] public float WatchYaw, WatchPitch;     // the look of the watch on top of yaw / pitch (the rifle follows it)
    public bool Watching { get; private set; }
    float watchT; Vector3 watchPos;
    static readonly Vector3[] Sectors =        // yaw, pitch offset (degrees), seconds held
    {
        new(0f, 0f, 2.6f), new(-13f, 1.2f, 3.1f), new(-27f, 2.6f, 2.4f), new(-9f, 0.4f, 2.2f),
        new(9f, -0.6f, 2.8f), new(19f, 1.6f, 2.5f), new(5f, -0.2f, 2.0f), new(-18f, 3.2f, 2.9f),
    };
    const float SweepTime = 1.45f;

    void MenuWatch()
    {
        if (!target || !firstPerson) return;
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        if (!Watching) { Watching = true; watchT = 0; watchPos = transform.position; }
        watchT += dt;
        // where in the round of sectors: hold, then sweep to the next one
        float t = watchT, cycle = 0; foreach (var s in Sectors) cycle += s.z + SweepTime;
        t %= cycle; int i = 0;
        while (t > Sectors[i].z + SweepTime) { t -= Sectors[i].z + SweepTime; i = (i + 1) % Sectors.Length; }
        var from = Sectors[i]; var to = Sectors[(i + 1) % Sectors.Length];
        float k = t < from.z ? 0 : (t - from.z) / SweepTime;
        k = k * k * k * (k * (k * 6 - 15) + 10);                   // the head starts and stops gently, fast in between
        float y = Mathf.Lerp(from.x, to.x, k), p = Mathf.Lerp(from.y, to.y, k);
        // the eyes search the sector while the head holds: small, slow wanders
        float hold = 1 - Mathf.Sin(k * Mathf.PI);
        y += (Mathf.Sin(watchT * 0.9f) * 0.35f + Mathf.Sin(watchT * 2.3f + 1f) * 0.12f) * hold;
        p += (Mathf.Sin(watchT * 0.7f + 2f) * 0.2f) * hold;
        // controlled breathing: about four seconds a breath, the view rises a little on the in-breath
        float br = Mathf.Sin(watchT * 2f * Mathf.PI / 4.2f);
        p += br * 0.22f;
        WatchYaw = y; WatchPitch = p;
        transform.SetPositionAndRotation(watchPos + Vector3.up * (br * 0.0035f), Quaternion.Euler(pitch + p, yaw + y, -y * 0.03f));
    }

    void EndWatch()
    {
        if (!Watching) return;
        Watching = false; WatchYaw = WatchPitch = 0;
        transform.position = watchPos;
    }

    void LateUpdate()
    {
        if (GameStart.MenuOpen && !MenuMusic.Finished && !System.Environment.CommandLine.Contains("-autotest")) { MenuWatch(); return; }
        EndWatch();
        if (DiverIntro.OwnsCamera || MountedGun.OwnsCamera || Hold) return;          // the opening scene has the camera (it used to be overwritten here every frame)
        if (!target || GameStart.MenuOpen || Time.timeScale <= 0.0001f) return;
        var d = lookDelta; lookDelta = Vector2.zero;
        if (!externalInput && !GameStart.MenuOpen)
        {
            if (Mouse.current != null) d += Mouse.current.delta.ReadValue() * mouseSensitivity;
            if (Gamepad.current != null) d += Gamepad.current.rightStick.ReadValue() * stickSensitivity * Time.deltaTime;
            // click in the window to grab the mouse again (ESC pause menu is handled by GameStart)
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
            { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
            if (Cursor.lockState != CursorLockMode.Locked && Mouse.current != null) d -= Mouse.current.delta.ReadValue() * mouseSensitivity;   // don't spin while the mouse is free
        }
        yaw += d.x;
        pitch = Mathf.Clamp(pitch - d.y, target.prone ? -32f : minPitch, target.prone ? 14f : maxPitch);     // lying down the head only lifts so far
        target.yaw = yaw;

        // same camera feel as the web game: head bob synced to the steps, sprint widens the view
        // (+8, tactical +14), a little roll into strafes, a lean on start/stop and a dip on landing
        float dt = Time.deltaTime;
        float sp = target.Speed, runK = Mathf.Clamp01(sp / PlayerController.SprintMove);
        float bobK = Mathf.Clamp01(sp / PlayerController.JogSpeed) * (aimingFov ? 0.15f : 1f);
        float ph = target.StepPhase * 2f;                                  // two steps per locomotion cycle
        var bob = new Vector3(Mathf.Sin(ph) * (0.025f + 0.02f * runK), -Mathf.Abs(Mathf.Sin(ph)) * (0.03f + 0.05f * runK), 0) * bobK;
        sprintFov = Mathf.Lerp(sprintFov, target.Sprinting ? (!firstPerson ? sprintFovAdd : target.Tactical ? 14f : 8f) : 0f, 1 - Mathf.Exp(-6 * dt));
        var cam = GetComponent<Camera>();
        if (cam && !aimingFov) cam.fieldOfView = baseFov + sprintFov;
        roll = Mathf.Lerp(roll, -target.Strafe * 2.2f, 1 - Mathf.Exp(-6 * dt));
        startLean = Mathf.Lerp(startLean, Mathf.Clamp(target.AccelForward * 0.12f, -2.5f, 2.5f), 1 - Mathf.Exp(-8 * dt));
        // a fighter's head: tilts with the lean, and a little into fast turns (the body leads the turn)
        leanRoll = Mathf.Lerp(leanRoll, -target.Lean * 11f, 1 - Mathf.Exp(-12 * dt));
        turnRoll = Mathf.Lerp(turnRoll, firstPerson && !aimingFov ? -Mathf.Clamp(d.x / Mathf.Max(dt, 1e-4f) * 0.008f, -2.5f, 2.5f) : 0f, 1 - Mathf.Exp(-6 * dt));
        // swimming: the head rolls to the side with each arm and dips a little, as it does in a front crawl
        float sw = target.SwimBlend * Mathf.Clamp01(target.Speed / PlayerController.SwimSpeed);
        float swimRoll = Mathf.Sin(target.SwimPhase) * 5.5f * sw, swimPitch = (1.5f + Mathf.Sin(target.SwimPhase * 2f) * 1.2f) * sw;
        // urban prone (on his side under a car's sills): the view tilts 14 deg with him, not the body's 78 (PlayerController)
        urbanRoll = -target.UrbanSide * PlayerController.UrbanCamRoll * Mathf.SmoothStep(0, 1, target.UrbanT);
        var rot = Quaternion.Euler(pitch + startLean + swimPitch + ThrowPitch, yaw, roll + leanRoll + turnRoll + swimRoll + ThrowRoll + urbanRoll);
        if (firstPerson)
        {
            // eyes of the soldier: lower when crouched, a light bob (the gun does most of the moving)
            // (rolled on his side the eye is set over the ground itself, not over his feet' point: that stands a few cm off it)
            if (target.UrbanT > 0f)
            {
                float rootOver = 0.05f;
                foreach (var rg in Physics.RaycastAll(target.transform.position + Vector3.up * 0.3f, Vector3.down, 1f, collideWith, QueryTriggerInteraction.Ignore))
                    if (!rg.collider.transform.IsChildOf(target.transform) && rg.point.y < target.transform.position.y + 0.25f) { rootOver = Mathf.Clamp(target.transform.position.y - rg.point.y, 0f, 0.15f); break; }
                urbanEyeAt = PlayerController.UrbanEye - rootOver;
            }
            float eyeWant = target.Swimming ? PlayerController.FloatDepth + 0.13f : target.prone ? Mathf.Lerp(proneEye, urbanEyeAt, Mathf.SmoothStep(0, 1, target.UrbanT)) : EyeOverride > 0f ? EyeOverride : target.crouch ? crouchEye : eyeHeight;
            eye = Mathf.Lerp(eye, eyeWant, 1 - Mathf.Exp(-(target.prone || eye < crouchEye - 0.1f ? 5.5f : 10f) * dt));
            var eyePos = target.transform.position + Vector3.up * (eye + target.LandDip * 0.6f) + Quaternion.Euler(0, yaw, 0) * (new Vector3(0, 0, 0.1f) + bob * 0.55f);
            // leaning: head out to the side, never through the wall
            var side = Quaternion.Euler(0, yaw, 0) * Vector3.right; float leanWant = target.Lean * 0.34f;
            if (Mathf.Abs(leanWant) > 0.01f && Physics.SphereCast(eyePos, 0.13f, side * Mathf.Sign(leanWant), out var lh, Mathf.Abs(leanWant), collideWith, QueryTriggerInteraction.Ignore)
                && !lh.collider.transform.IsChildOf(target.transform)) leanWant = Mathf.Sign(leanWant) * Mathf.Max(0, lh.distance - 0.03f);
            leanOff = Mathf.Lerp(leanOff, leanWant, 1 - Mathf.Exp(-14 * dt));
            eyePos += side * leanOff + Vector3.down * Mathf.Abs(leanOff) * 0.18f;
            // the eye that low: never so near the ground that the near plane (and the view model's) cuts into it
            // (looked for from just over the eye: from higher up, lying beside a car, it found the sill above him and lifted the eye into the car)
            if (target.prone && Physics.Raycast(eyePos + Vector3.up * 0.12f, Vector3.down, out var gh, 0.6f, collideWith, QueryTriggerInteraction.Ignore)
                && !gh.collider.transform.IsChildOf(target.transform) && eyePos.y < gh.point.y + MinEyeOverGround) eyePos.y = gh.point.y + MinEyeOverGround;
            EyeOverGround = -1f; float gBest = 9f;
            foreach (var g2 in Physics.RaycastAll(eyePos + Vector3.up * 0.05f, Vector3.down, 3f, collideWith, QueryTriggerInteraction.Ignore))
                if (!g2.collider.transform.IsChildOf(target.transform) && g2.distance < gBest) { gBest = g2.distance; EyeOverGround = eyePos.y - g2.point.y; }
            transform.SetPositionAndRotation(eyePos, rot);
            if (cam) cam.nearClipPlane = 0.02f;
            faded = false; packFaded = false;
            return;
        }
        if (cam) cam.nearClipPlane = 0.08f;
        // Over the shoulder the camera does NOT bob with the steps: the soldier's own body already runs, and a
        // camera bouncing 8 cm a step behind him made the whole picture shake on every stride. It follows him
        // steadily instead - the height eased a little so kerbs and step-ups do not jolt the view.
        var at = target.transform.position;
        if (!followSet || (at - followPos).sqrMagnitude > 4f) { followPos = at; followSet = true; }
        followPos = new Vector3(at.x, Mathf.SmoothDamp(followPos.y, at.y, ref followVy, 0.07f, Mathf.Infinity, dt), at.z);
        // the state: what the rig eases to
        float aimK = Mathf.SmoothStep(0, 1, tpAim), scoped = tpScope ? Mathf.InverseLerp(0.75f, 1f, tpAim) : 0f;
        float wantDist = Mathf.Lerp(exploreDist, aimDist, aimK), wantSide = Mathf.Lerp(exploreSide, aimSide, aimK), wantH = Mathf.Lerp(exploreHeight, aimHeight, aimK);
        string st = aimK > 0.5f ? "aim" : "explore";
        if (target.Sprinting) { wantDist = sprintDist; wantSide = exploreSide; st = "sprint"; }
        if (target.prone) { wantH = Mathf.Lerp(proneHeight, UrbanPivot, Mathf.SmoothStep(0, 1, target.UrbanT)); wantDist = Mathf.Lerp(proneDist, aimDist + 0.15f, aimK); wantSide = Mathf.Lerp(0.40f, aimSide, aimK); st = "prone"; }
        else if (EyeOverride > 0f) { wantH = EyeOverride - 0.06f; st = "cover"; }
        else if (target.crouch) { wantH = Mathf.Lerp(crouchHeight, crouchAimHeight, aimK); st = st == "aim" ? "crouch aim" : "crouch"; }
        // aiming down behind cover (owner's picture 3): the camera at the height of the sights and further out to the side, so the
        // gun's side, his cheek on the stock and both hands are seen past his head - above the sight line it looked down on his
        // back and head and the gun was hidden behind them
        if (!target.prone && (target.crouch || EyeOverride > 0f)) { wantSide = Mathf.Lerp(wantSide, crouchAimSide, aimK); wantDist = Mathf.Lerp(wantDist, crouchAimDist, aimK); }
        if (target.Swimming) { wantH = PlayerController.FloatDepth + 0.55f; wantDist = exploreDist + 0.4f; st = "swim"; }
        // the scope: the camera goes in to his eye and the body is faded - the glass fills the picture
        wantDist = Mathf.Lerp(wantDist, 0.12f, scoped); wantSide = Mathf.Lerp(wantSide, 0.035f, scoped); wantH = Mathf.Lerp(wantH, wantH + 0.08f, scoped);
        if (scoped > 0.5f) st = "scope";
        // looking up the camera comes in under him (it would go into the ground), looking down it rises and stands off
        float up01 = Mathf.InverseLerp(0f, minPitch, pitch), down01 = Mathf.InverseLerp(15f, maxPitch, pitch);
        wantDist *= 1f - 0.30f * up01 + 0.18f * down01; wantH += 0.16f * down01 - 0.10f * up01;
        TpState = st;
        float ease = 1 - Mathf.Exp(-(aimK > 0.01f && aimK < 0.99f ? 16f : 9f) * dt);
        tDist = Mathf.Lerp(tDist, wantDist, ease); tSide = Mathf.Lerp(tSide, wantSide, ease);
        tHeight = Mathf.Lerp(tHeight, wantH, 1 - Mathf.Exp(-(target.prone ? 5.5f : 9f) * dt));
        // the side: over his left shoulder when the gun is on it (X, or leaning out to the left), in ~0.25 s
        // and over the other shoulder for as long as a wall close on this side has no room for the camera
        // (Dec 2026: a wall half a metre to his right took the pivot into his back, and he covered the reticle)
        bool camLeft = tpLeft != swapForWall;
        sideK = Mathf.MoveTowards(sideK, camLeft ? -1f : 1f, dt * 2f / PlayerBodyPose.ShoulderSwapTime);      // (over with the rifle, in the time the change of shoulder takes)
        float sideOff = tSide * Mathf.SmoothStep(-1f, 1f, sideK * 0.5f + 0.5f);
        // rolled on his side: over the upper side of him (over the lower, his legs and back filled the view), a little higher
        if (target.UrbanT > 0f) sideOff = Mathf.Lerp(sideOff, -target.UrbanSide * 0.62f, Mathf.SmoothStep(0, 1, target.UrbanT));
        // leaning (Q / E): the camera goes out with his head
        tpLeanOff = Mathf.Lerp(tpLeanOff, target.Lean * 0.30f, 1 - Mathf.Exp(-12 * dt));
        rot = Quaternion.Euler(pitch + startLean * 0.3f, yaw, roll * 0.5f + leanRoll * 0.6f + swimRoll + urbanRoll);
        var flat = Quaternion.Euler(0, yaw, 0);
        // 1) from his chest out to the shoulder pivot: a wall close at his side takes the pivot in towards him
        var chest = followPos + Vector3.up * (target.LandDip + Mathf.Min(tHeight, 1.30f));
        var pivot = followPos + Vector3.up * (target.LandDip + tHeight) + flat * new Vector3(sideOff + tpLeanOff, 0f, 0f);
        float roomWant = 1f;
        if (Physics.SphereCast(chest, 0.15f, pivot - chest, out var ph1, Vector3.Distance(chest, pivot), collideWith, QueryTriggerInteraction.Ignore) && !ph1.collider.transform.IsChildOf(target.transform))
            roomWant = Mathf.Clamp01((ph1.distance - 0.03f) / Mathf.Max(0.01f, Vector3.Distance(chest, pivot)));
        chestRoom = roomWant < chestRoom ? roomWant : Mathf.Lerp(chestRoom, roomWant, 1 - Mathf.Exp(-6 * dt));      // in at once, out eased
        if (Mathf.Abs(sideK) > 0.95f)
        {
            var other = followPos + Vector3.up * (target.LandDip + tHeight) + flat * new Vector3(-(sideOff + tpLeanOff), 0f, 0f);
            bool otherFree = !Physics.SphereCast(chest, 0.15f, other - chest, out var ph2, Vector3.Distance(chest, other), collideWith, QueryTriggerInteraction.Ignore) || ph2.collider.transform.IsChildOf(target.transform);
            if (roomWant < 0.55f && otherFree) swapForWall = !swapForWall;
            else if (swapForWall && roomWant > 0.95f && Time.time > swapCheckAt) { swapCheckAt = Time.time + 0.5f; if (!WallOn(chest, tpLeft ? -1f : 1f, flat)) swapForWall = false; }
        }
        pivot = Vector3.Lerp(chest, pivot, chestRoom);
        // 2) from the pivot back to where the camera wants to be
        var want = pivot - rot * Vector3.forward * tDist;
        if (Physics.SphereCast(pivot, 0.16f, want - pivot, out var hit, tDist, collideWith, QueryTriggerInteraction.Ignore)
            && !hit.collider.transform.IsChildOf(target.transform))
            want = pivot + (want - pivot).normalized * Mathf.Max(0.12f, hit.distance - 0.04f);
        transform.SetPositionAndRotation(want, rot);
        DistNow = Vector3.Distance(want, pivot); PivotH = pivot.y - at.y;
        // on the sights the pack on his back goes (it hid the gun's side from the camera over his shoulder)
        var wcp = target.GetComponent<WeaponController>(); var pk = wcp ? wcp.RocketPack : null;
        bool packOff = fadePackOnSights && aimK > 0.5f && !faded && pk;
        if (packOff != packFaded && pk)
        {
            packFaded = packOff; packR = pk.GetComponentsInChildren<Renderer>(true);
            foreach (var r in packR) if (r) r.shadowCastingMode = packOff ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : UnityEngine.Rendering.ShadowCastingMode.On;
        }
        // in very close (a wall behind him, the scope) his head and kit are faded out, not cut by the near plane
        var headB = target.Head;
        bool fade = scoped > 0.5f || (headB && Vector3.Distance(want, headB.position) < 0.52f);
        if (fade != faded)
        {
            faded = fade; packFaded = false;        // (the pack's own fade is laid again over whatever this sets)
            if (fade || fadeR == null) fadeR = target.GetComponentsInChildren<Renderer>();
            foreach (var r in fadeR) if (r && !(r is ParticleSystemRenderer)) r.shadowCastingMode = fade ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : UnityEngine.Rendering.ShadowCastingMode.On;
        }
    }
    /// <summary>For the probe: the camera's distance from its pivot and the pivot's height over his feet (third person).</summary>
    public float DistNow, PivotH;
}
