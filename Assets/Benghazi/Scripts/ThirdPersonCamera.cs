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
    float sprintFov, roll, startLean, eye = 1.62f, leanOff, leanRoll, turnRoll;
    Vector3 followPos; float followVy; bool followSet;

    void Start()
    {
        if (target) yaw = target.yaw;
        // small street detail is not worth drawing far away: layer 20 = props (kerbs, rubble, poles), 21 = flat marks (cracks, paint)
        var c = GetComponent<Camera>();
        if (c) { var d = new float[32]; d[20] = 190f; d[21] = 110f; d[22] = 280f; /* 22 = building kit facades */ c.layerCullDistances = d; c.layerCullSpherical = true; }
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
        sprintFov = Mathf.Lerp(sprintFov, target.Sprinting ? (target.Tactical ? 14f : 8f) : 0f, 1 - Mathf.Exp(-6 * dt));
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
        var rot = Quaternion.Euler(pitch + startLean + swimPitch, yaw, roll + leanRoll + turnRoll + swimRoll);
        if (firstPerson)
        {
            // eyes of the soldier: lower when crouched, a light bob (the gun does most of the moving)
            float eyeWant = target.Swimming ? PlayerController.FloatDepth + 0.13f : target.prone ? proneEye : EyeOverride > 0f ? EyeOverride : target.crouch ? crouchEye : eyeHeight;
            eye = Mathf.Lerp(eye, eyeWant, 1 - Mathf.Exp(-(target.prone || eye < crouchEye - 0.1f ? 5.5f : 10f) * dt));
            var eyePos = target.transform.position + Vector3.up * (eye + target.LandDip * 0.6f) + Quaternion.Euler(0, yaw, 0) * (new Vector3(0, 0, 0.1f) + bob * 0.55f);
            // leaning: head out to the side, never through the wall
            var side = Quaternion.Euler(0, yaw, 0) * Vector3.right; float leanWant = target.Lean * 0.34f;
            if (Mathf.Abs(leanWant) > 0.01f && Physics.SphereCast(eyePos, 0.13f, side * Mathf.Sign(leanWant), out var lh, Mathf.Abs(leanWant), collideWith, QueryTriggerInteraction.Ignore)
                && !lh.collider.transform.IsChildOf(target.transform)) leanWant = Mathf.Sign(leanWant) * Mathf.Max(0, lh.distance - 0.03f);
            leanOff = Mathf.Lerp(leanOff, leanWant, 1 - Mathf.Exp(-14 * dt));
            eyePos += side * leanOff + Vector3.down * Mathf.Abs(leanOff) * 0.18f;
            transform.SetPositionAndRotation(eyePos, rot);
            if (cam) cam.nearClipPlane = 0.02f;
            return;
        }
        if (cam) cam.nearClipPlane = 0.2f;
        // Over the shoulder the camera does NOT bob with the steps: the soldier's own body already runs, and a
        // camera bouncing 8 cm a step 3 m behind him made the whole picture shake on every stride. It follows
        // him steadily instead - the height eased a little so kerbs and step-ups do not jolt the view.
        var at = target.transform.position;
        if (!followSet || (at - followPos).sqrMagnitude > 4f) { followPos = at; followSet = true; }
        followPos = new Vector3(at.x, Mathf.SmoothDamp(followPos.y, at.y, ref followVy, 0.07f, Mathf.Infinity, dt), at.z);
        rot = Quaternion.Euler(pitch + startLean * 0.3f, yaw, roll * 0.5f + leanRoll + swimRoll);
        var pivot = followPos + Vector3.up * target.LandDip + Quaternion.Euler(0, yaw, 0) * shoulder;
        var want = pivot - rot * Vector3.forward * distance;
        // keep the camera out of walls
        if (Physics.SphereCast(pivot, 0.2f, want - pivot, out var hit, distance, collideWith, QueryTriggerInteraction.Ignore)
            && !hit.collider.transform.IsChildOf(target.transform))
            want = pivot + (want - pivot).normalized * Mathf.Max(0.3f, hit.distance - 0.1f);
        transform.SetPositionAndRotation(want, rot);
    }
}
