using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

// The enemy's gun turned on them. A technical whose driver and gunner are both dead, and the truck still whole,
// stands abandoned (Technical.Abandoned). Walk up to its bed and press E (gamepad: X/Square): the dead are pulled out,
// you climb on to the gun's seat and the nearest of your squad runs to the cab and takes the wheel. He drives on
// towards the objective and stops as soon as there is an enemy in the open within 55 m, so the gun has a steady
// platform; with no one of yours near enough to drive, the truck stays where it is and the gun still turns.
// On the gun: the mouse (right stick) lays it - round on its carriage, up in its cradle (the ZU-23-2 to 82 degrees,
// it is an anti-aircraft gun) - the left button (right trigger) fires, the two barrels in turn, high-explosive
// rounds that burst where they land; R (Y/Triangle) a new pair of boxes; the right button looks through the sight.
// E again, at any moment, and you jump down beside the truck (your driver gets out too). If the truck is wrecked
// with you on it, you are thrown off, hurt.
[DefaultExecutionOrder(700)]
public class MountedGun : MonoBehaviour
{
    public static bool OwnsCamera, On, ProbeFree;
    public static MountedGun Instance;
    public static int Mounts, Dismounts, Ejects, Rounds, Kills, HitsOnMen, Reloads;
    public static string Report = "";
    public static float DriverFrom = -1f;          // how far off the man who took the wheel was
    [System.NonSerialized] public bool probePress, probeFire; [System.NonSerialized] public Vector2 probeLook;

    PlayerController pc; WeaponController wc; CharacterController cc; PlayerHealth ph; Camera cam;
    Technical tk, near; SquadMateAI mateAi; readonly List<GameObject> mateGuns = new();
    readonly List<Renderer> hidden = new();
    float yaw, pitch, shownUp, shownYaw, nextShot, reloadUntil, shake, fov0, zoom; int ammo, boxes; bool barrel;
    string prompt = "";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Cine = false; CineRuns = CineSkips = BodiesDropped = 0; LastDropHeight = 0; GunnerBody = DriverBody = null; LastTaken = null; OwnsCamera = On = false; Instance = null; DriverFrom = -1f; Mounts = Dismounts = Ejects = Rounds = Kills = HitsOnMen = Reloads = 0; Report = ""; }

    public static void Ensure(Transform player)
    {
        if (player && !player.GetComponent<MountedGun>()) player.gameObject.AddComponent<MountedGun>();
    }

    void Awake()
    {
        Instance = this; pc = GetComponent<PlayerController>(); wc = GetComponent<WeaponController>(); cc = GetComponent<CharacterController>(); ph = GetComponent<PlayerHealth>();
    }

    /// <summary>For the probes: lay the gun on a point.</summary>
    public void LayOn(Vector3 world)
    {
        if (!On || !tk) return; var m = tk.Model;
        for (int i = 0; i < 3; i++)          // the sight's line, not the pivot's: lay, move the sight with it, lay again
        {
            var from = m.eye ? m.eye.position : m.yaw.position;
            var local = m.body.InverseTransformDirection((world - from).normalized);
            yaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg; pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(local.y, -1, 1)) * Mathf.Rad2Deg, -8f, tk.AntiAircraft ? 82f : 60f);
            m.yaw.localRotation = Quaternion.Euler(0, yaw, 0); m.cradle.localRotation = Quaternion.Euler(-pitch, 0, 0);
        }
    }
    public int Ammo => ammo;
    /// <summary>For the probes: the heading and elevation asked of the gun, and the elevation it shows.</summary>
    public void ProbeAim(float y, float p) { yaw = y; pitch = p; }
    public float ShownUp => shownUp; public float AskedYaw => yaw; public float ShownYaw => shownYaw;

    public Technical Current => tk;
    public Technical Near => near;
    int Capacity => tk && tk.AntiAircraft ? 100 : 150;
    float Interval => tk && tk.AntiAircraft ? 0.055f : 0.1f;

    [System.NonSerialized] public bool probeFist;
    bool PressF()
    {
        if (probeFist) { probeFist = false; FistFrom = "probe"; return true; }
        if (GameStart.MenuOpen) return false;
        var k = Keyboard.current; var g = Gamepad.current;
        if (k != null && k.fKey.wasPressedThisFrame) { FistFrom = "key F"; return true; }
        if (g != null && g.dpad.up.wasPressedThisFrame) { FistFrom = "gamepad"; return true; }
        return false;
    }

    // the fist on the cab roof (F, gamepad d-pad up): the first bang sends the driver to give them the tail, the second,
    // harder, stops him (Technical.Bang). The gunner's left fist is seen coming down on the steel just ahead of the
    // gun (CabFist): two blows for the order to move, three harder ones to stop him. Each blow's sound at the roof and
    // the jolt of the sight on the frame it lands; the order goes to the driver with the first, and his shout on the radio
    public static string LastFist = "", FistFrom = ""; float fistUntil; string fistLine = "";
    readonly CabFist cabFist = new CabFist();
    public const float NearOnGun = 0.2f;
    void Fist()
    {
        if (!tk || cabFist.Busy || Time.time < fistUntil - 0.6f) return;
        bool hard = tk.Ordered == Technical.Order.Turning;
        if (cabFist.Build(wc ? wc.View : null)) cabFist.Start(hard, (k, at) => Blow(k, at, hard));
        else Blow(0, tk.Model.driverSeat ? tk.Model.driverSeat.position + Vector3.up * 0.95f : tk.transform.position + Vector3.up * 1.9f, hard);
    }

    void Blow(int k, Vector3 at, bool hard)
    {
        if (!tk) return;
        MetalKnock.Play(hard ? MetalKnock.FistHard : MetalKnock.FistKnock, at, (hard ? 1f : 0.8f) * (k == 0 ? 1f : 0.88f), 0.55f, 1f - 0.025f * k);
        shake = Mathf.Min(1f, shake + (hard ? 0.6f : 0.4f));
        if (k > 0) return;
        Debug.Log($"[fist] {FistFrom} at {Time.time:F1}: {(hard ? "hard" : "order")}");
        string r = tk.Bang(cam ? Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized : tk.transform.forward);
        LastFist = r; fistUntil = Time.time + 1.4f;
        string who = mateAi ? mateAi.DisplayName : Loc.T("السائق", "Driver");
        fistLine = r == "tail" ? Loc.T("تحرّك — أعطِهم المؤخرة!", "Move - give them the tail!") : r == "halt" ? Loc.T("قف!", "Stop!") : Loc.T("لا أحد خلف المقود", "Nobody at the wheel");
        if (r == "tail") TacticalHud.PostRadio(who, Loc.T("حاضر! أستدير وأعطيك المؤخرة نحوهم!", "Got it! Turning - the tail's yours on them!"));
        else if (r == "halt") TacticalHud.PostRadio(who, Loc.T("ثابتين! العربة متوقفة — ارمِ!", "Holding! She's stopped - fire!"));
    }

    bool PressE()
    {
        if (probePress) { probePress = false; return true; }
        if (GameStart.MenuOpen) return false;
        var k = Keyboard.current; var g = Gamepad.current;
        return (k != null && k.eKey.wasPressedThisFrame) || (g != null && g.buttonWest.wasPressedThisFrame);
    }

    void Update()
    {
        if (!On)
        {
            near = null; prompt = "";
            if (ph && ph.Dead) return;
            float best = 4.2f;
            foreach (var t in Technical.All)
            {
                if (!t || !t.Abandoned || t.Model == null || !t.Model.yaw) continue;
                float d = Vector3.Distance(transform.position, t.Model.yaw.position - Vector3.up * 0.6f);
                if (d < best) { best = d; near = t; }
            }
            if (near) { prompt = Loc.T("[E] اصعد إلى رشاش العربة", "[E] Get on the truck's gun"); if (PressE()) Mount(near); }
            return;
        }
        if (Cine) { if (tk && tk.Wrecked) skipCine = true; return; }
        if (MissionDirector.CineCam) return;
        if (!tk || tk.Wrecked || (ph && ph.Dead)) { Eject(); return; }
        if (PressE()) { Dismount(); return; }
        if (PressF()) Fist();
        Aim(); Fire();
    }

    // ---------------------------------------------------------------------------------------------------------
    public void Mount(Technical t)
    {
        if (On || !t || !t.Abandoned) return;
        cam = Camera.main; if (!cam) return;
        // a commando takes the wheel the moment you take the gun: the nearest of the squad standing, wherever he is
        // (the cinematic brings him running to the door); none of them left on his feet, one of the BTR's men
        mateAi = SquadManager.Mates.Where(m => m && !m.IsDown && m.isActiveAndEnabled)
                                    .OrderBy(m => Vector3.Distance(m.transform.position, t.transform.position)).FirstOrDefault()
              ?? SquadManager.Troopers.Where(m => m && !m.IsDown && m.isActiveAndEnabled)
                                    .OrderBy(m => Vector3.Distance(m.transform.position, t.transform.position)).FirstOrDefault();
        DriverFrom = mateAi ? Vector3.Distance(mateAi.transform.position, t.transform.position) : -1f;
        GameObject mateGo = null;
        if (mateAi)
        {
            mateGo = mateAi.gameObject;
            var ag = mateGo.GetComponent<UnityEngine.AI.NavMeshAgent>(); if (ag) ag.enabled = false;
            mateAi.enabled = false;
            mateGuns.Clear();
            foreach (var tr in mateGo.GetComponentsInChildren<Transform>(true)) if (tr.name == "Rifle" && tr.gameObject.activeSelf) { tr.gameObject.SetActive(false); mateGuns.Add(tr.gameObject); }
        }
        tk = t;
        On = OwnsCamera = true; Mounts++;
        // the player: off his feet, his own weapons put away (his body stays in sight for the cinematic)
        if (cc) cc.enabled = false; if (pc) pc.enabled = false;
        if (wc) { wc.frozen = true; wc.fireHeld = wc.aimHeld = false; if (wc.View) wc.View.visible = false; }
        fov0 = cam.fieldOfView; zoom = 0;
        if (wc) cabFist.Build(wc.View);                                         // the arm for the fist, made now (inactive) - no hitch on the first F
        StartCoroutine(Takeover(t, mateGo));
    }

    // ---------------------------------------------------------------------------------------------------------
    // The cinematic of taking the truck (about six seconds; Space / Enter / gamepad A skips it):
    //   1. from the side the dead will fall to: you climb into the bed, take the dead gunner under the arms and heave
    //      him over the side - he drops some 80 cm from the rail to the road and lands with the thud of a body
    //   2. from ahead of the cab on the driver's side: your mate runs up, pulls the door open, drags the dead driver
    //      out on to the road, gets in behind the wheel and slams the door
    //   3. back to the gun, behind its sight; the truck moves off, carefully, stopping as soon as there is contact
    public static bool Cine; public static int CineRuns, CineSkips, BodiesDropped; public static float LastDropHeight;
    // the dead under physics (EnemyRagdoll): held by the chest, arms, legs and head hanging, let go clear of the truck
    public static EnemyRagdoll GunnerBody, DriverBody; public static Technical LastTaken;
    /// <summary>For the probes: the side the dead gunner goes over (+1 the truck's right, -1 its left, 0 as the fight decides), and how the heave was laid out.</summary>
    public static int ProbeSide; public static string ProbeHeave = ""; public static bool ProbeNearDoor; public static float ProbeDriverShift;
    // a body's room beside the truck's bed: 0.3-1.9 m out from its side, knee to chest high, nothing of the world there
    static bool RoomBeside(Transform tr, Vector3 side)
    {
        var c = tr.position + side * 1.1f - tr.forward * 1.3f + Vector3.up * 0.75f;
        foreach (var h in Physics.OverlapBox(c, new Vector3(0.8f, 0.4f, 0.9f), Quaternion.LookRotation(tr.forward, Vector3.up), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (!h.transform.IsChildOf(tr) && !NoClip.IsMan(h)) return false;
        return true;
    }
    float cineT0; bool skipCine; string cineLine = "";
    System.Collections.IEnumerator Takeover(Technical t, GameObject mateGo)
    {
        Cine = true; CineRuns++; skipCine = false; cineT0 = Time.time; ProbeDriverShift = 0f;
        var m = t.Model; var tr = t.transform; var up = Vector3.up;
        // the dead go over the side away from the fight
        Vector3 threat = transform.position; float bd = float.MaxValue;
        foreach (var e in EnemyAI.All) if (e && !e.IsDead) { float d = Vector3.Distance(e.transform.position, tr.position); if (d < bd) { bd = d; threat = e.transform.position; } }
        if (bd == float.MaxValue) threat = tr.position + tr.right * 10f;
        var side = tr.right * (Vector3.Dot(tr.right, threat - tr.position) > 0 ? -1f : 1f);
        var gunnerC = t.GunnerCrew; var driverC = t.DriverCrew;
        float clock = 0f;
        bool Skip() { var k = Keyboard.current; var g = Gamepad.current; return skipCine || (k != null && (k.spaceKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame)) || (g != null && g.buttonSouth.wasPressedThisFrame); }
        void Shot(Vector3 from, Vector3 at, float fov) { if (cam && !ProbeFree) { cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from)); cam.fieldOfView = fov; } }
        float E(float a, float b) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, clock));

        // ---- 1. the gunner
        var seat = m.gunnerSeat ? m.gunnerSeat.position : tr.position + up * 1.3f;
        // over the side away from the enemy - unless that side falls away (the truck at the edge of the promenade, the
        // sea wall): then over the other side, on to the road it stands on
        if (Mathf.Abs(Ground(tr.position + side * 1.65f - tr.forward * 1.3f).y - tr.position.y) > 0.35f
            && Mathf.Abs(Ground(tr.position - side * 1.65f - tr.forward * 1.3f).y - tr.position.y) <= 0.35f) side = -side;
        // nor against something standing beside the bed (the promenade's rail, a wall, a car): room for him to fall wanted
        if (!RoomBeside(tr, side) && RoomBeside(tr, -side)) side = -side;
        if (ProbeSide != 0) side = tr.right * ProbeSide;
        // Laid out from the truck's bed, not from the seat. (Measured, -heaveprobe: the twin 23's seat rides 0.84 m from
        // its pedestal and turns with the gun; "0.8 m to the side of the seat" let him go anywhere from the middle of
        // the bed - where he stayed, 0.75 m up, under the man now on the gun - to 0.7 m outside the rail, from where he
        // came down 2.2 m off. And the hands that took him stood 0.55 m the other way: outside the bed, in the air.)
        //   - he goes over the rail of the chosen side, 0.15 m outside it, level with the seat along the truck but
        //     inside the bed's length and 0.6 m clear of the barrels where they stand out over that rail
        //   - the seat on the other side of the gun: carried round the mount, not through it, and given the time for it
        //   - the man who takes him stands on the bed floor beside the seat, behind the way the body goes
        const float HalfBed = 0.95f;
        float sgn = Vector3.Dot(side, tr.right) > 0 ? 1f : -1f;
        var seatL = tr.InverseTransformPoint(seat); var pedL = m.yaw ? tr.InverseTransformPoint(m.yaw.position) : new Vector3(0, seatL.y, -1.4f);
        var gunL = m.yaw ? tr.InverseTransformDirection(m.yaw.forward) : Vector3.forward; gunL.y = 0;
        float zLo = pedL.z - 0.9f, zHi = pedL.z + 0.3f;
        // the driver's door is on the left and he is put out of it next, by the front wheel: over that side the gunner goes
        // from the rear half of the bed. (Measured: let go level with a seat turned to the cab he came down 0.55 to 1.6 m
        // from where the driver then lay, bone to bone, and once in eight the driver was set down on him.)
        float zTop = sgn < 0 && !ProbeNearDoor ? pedL.z - 0.3f : zHi, railZ = Mathf.Clamp(seatL.z, zLo, zTop);
        if (gunL.x * sgn > 0.25f)
        {
            float zB = pedL.z + gunL.z / Mathf.Abs(gunL.x) * (HalfBed + 0.1f);       // where the barrels cross that rail
            if (Mathf.Abs(railZ - zB) < 0.6f)
            {
                float za = zB - 0.6f, zb = zB + 0.6f; bool aIn = za >= zLo, bIn = zb <= zTop;
                railZ = aIn && bIn ? (Mathf.Abs(za - seatL.z) < Mathf.Abs(zb - seatL.z) ? za : zb) : aIn ? za : bIn ? zb : (zB - zLo > zTop - zB ? zLo : zTop);
            }
        }
        var overL = new Vector3(sgn * (HalfBed + 0.10f), 0, railZ);
        var p0 = transform.position;
        var over = tr.TransformPoint(overL); over.y = tr.position.y + 0.88f;                                     // his hips on the rail, ready to go over
        // round the mount: the two ways out from the pedestal (to the seat, to the place on the rail), and between them
        Vector2 ra = new Vector2(seatL.x - pedL.x, seatL.z - pedL.z), rb2 = new Vector2(overL.x - pedL.x, overL.z - pedL.z);
        // (only where the straight way would take his chest within 0.6 m of the pedestal: through the gun)
        var wayL = rb2 - ra; float along = wayL.sqrMagnitude > 1e-4f ? Mathf.Clamp01(Vector2.Dot(-ra, wayL) / wayL.sqrMagnitude) : 0f;
        bool round = (ra + wayL * along).magnitude < 0.6f;
        var mid = ra.normalized + rb2.normalized; if (mid.magnitude < 0.2f) mid = new Vector2(0, -1f);
        var viaL = new Vector3(Mathf.Clamp(pedL.x + mid.normalized.x * 1.2f, -0.8f, 0.8f), 0, Mathf.Clamp(pedL.z + mid.normalized.y * 1.2f, zLo - 0.2f, zHi + 0.3f));
        var via = tr.TransformPoint(viaL);
        // where he stands to take him: beside the seat, across the way the body will go, on the bed
        var goL = new Vector2(overL.x - seatL.x, overL.z - seatL.z); var tanL = ra.magnitude > 0.3f ? new Vector2(-ra.y, ra.x).normalized : new Vector2(-sgn, 0);
        if (Vector2.Dot(tanL, round ? new Vector2(viaL.x - seatL.x, viaL.z - seatL.z) : goL) > 0) tanL = -tanL;
        var stand = tr.TransformPoint(new Vector3(Mathf.Clamp(seatL.x + tanL.x * 0.55f, -0.62f, 0.62f), 0, Mathf.Clamp(seatL.z + tanL.y * 0.55f, zLo - 0.15f, zHi + 0.55f))); stand.y = tr.position.y + 0.84f;
        float way = round ? Vector3.Distance(seat, via) * 0.8f + Vector3.Distance(via, over) * 0.8f : Vector3.Distance(seat, over);
        float tLet = 0.95f + Mathf.Clamp(way / 2.3f, 0.55f, 1.15f), tEnd = tLet + 1.1f;                    // (0.55 s to the near rail, as it was)
        var land = ClearGround(tr.TransformPoint(new Vector3(sgn * 1.65f, 0, railZ)), Quaternion.LookRotation(tr.forward, up), tr) + up * 0.14f;
        over.y = Mathf.Clamp(land.y - 0.14f + 0.82f, tr.position.y + 0.80f, tr.position.y + 0.95f);     // about 80 cm to the road, never through the rail
        var lie = Quaternion.LookRotation(tr.forward, up) * Quaternion.Euler(-90f, 0, Vector3.Dot(side, tr.right) > 0 ? 25f : -25f);
        ProbeHeave = $"the seat {seatL:F2} in the truck, he stands at {tr.InverseTransformPoint(stand):F2}, the body goes over at {tr.InverseTransformPoint(over):F2}{(round ? $" round by {viaL:F2}" : "")}, let go at {tLet:F2} s";
        var truckCols = t.GetComponentsInChildren<Collider>(true);
        LastTaken = t; GunnerBody = DriverBody = null;
        EnemyRagdoll gr = null; Vector3 cStart = default; Quaternion cRot0 = default; bool landed = false, let = false; float relY = over.y;
        if (gunnerC)
        {
            gunnerC.TakeOut();
            gr = EnemyRagdoll.For(gunnerC.gameObject);
            if (gr)
            {
                GunnerBody = gr; gr.IgnoreWith(cc); if (mateGo) gr.IgnoreWith(mateGo.GetComponent<Collider>());
                gr.onLand = (r, at, v) => { if (landed || at.y > tr.position.y + 0.35f) return; landed = true; BodiesDropped++; LastDropHeight = relY - at.y; SeatedCrew.Thud(at, Mathf.Clamp(v / 3.5f, 0.6f, 1f)); };
            }
            else { cStart = gunnerC.transform.position; cRot0 = gunnerC.transform.rotation; }
        }
        var seatPose = GetComponent<SeatPose>();
        cineLine = Loc.T("يصعد إلى صندوق العربة ويزيح جثة الرامي", "Into the bed - the dead gunner heaved over the side");
        while (clock < tEnd && !Skip())
        {
            clock += Time.deltaTime;
            float u = E(0f, 0.9f);
            if (clock < tLet + 0.1f)
            {
                transform.position = Vector3.Lerp(p0, stand, u) + up * Mathf.Sin(u * Mathf.PI) * 0.45f;
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(Vector3.ProjectOnPlane(seat - transform.position, up).normalized + tr.forward * 1e-3f), Time.deltaTime * 6f);
            }
            else if (!seatPose && m.gunnerSeat)
            {
                // the seat is his now: behind the gun, his hands on its handwheels, his feet on the footrest
                seatPose = gameObject.AddComponent<SeatPose>();
                seatPose.seat = m.gunnerSeat; seatPose.hL = m.gunnerHandL; seatPose.hR = m.gunnerHandR; seatPose.fL = m.gunnerFootL; seatPose.fR = m.gunnerFootR;
            }
            if (gunnerC && gr)
            {
                if (clock >= 0.95f && !let && !gr.On) { gr.Carry(truckCols); cStart = gr.ChestPos; cRot0 = gr.ChestRot; }
                if (gr.On && !let)
                {
                    // taken under the arms: lifted out of the seat and over the rail - the rest of him hangs and swings
                    float v = E(0.95f, tLet);
                    var chestTo = over + up * 0.45f + side * 0.05f; var viaC = via; viaC.y = Mathf.Lerp(cStart.y, chestTo.y, 0.5f);
                    var at = round ? Vector3.Lerp(Vector3.Lerp(cStart, viaC, v), Vector3.Lerp(viaC, chestTo, v), v) : Vector3.Lerp(cStart, chestTo, v);
                    gr.MoveCarry(at + up * Mathf.Sin(v * Mathf.PI) * 0.22f, Quaternion.Slerp(cRot0, lie * Quaternion.Euler(60f, 0, 0), v * 0.8f));     // tipped over the rail as he goes, his head outward
                    if (clock >= tLet) { let = true; relY = gr.HipsPos.y; gr.Release(side * 2.05f + up * 0.7f, Vector3.Cross(up, side) * 3.2f); }      // (let go 0.15 m outside the rail: at 2.2 m/s out he came down 1.2 to 1.9 m off the side, at 1.9 once only 0.3; 1.1 to 1.6 wanted)
                }
            }
            else if (gunnerC && !landed)
            {
                // no humanoid to put under physics (the drawn figure): moved by hand as before
                if (clock < 1.55f) { float v = E(0.95f, 1.55f); gunnerC.transform.SetPositionAndRotation(Vector3.Lerp(cStart, over, v) + up * Mathf.Sin(v * Mathf.PI) * 0.18f, Quaternion.Slerp(cRot0, lie, v * 0.65f)); }
                else
                {
                    float f = Mathf.Clamp01((clock - 1.55f) / 0.4f);
                    gunnerC.transform.SetPositionAndRotation(Vector3.Lerp(over, land, f) + up * ((over.y - land.y) * (1 - f * f) - (over.y - land.y) * (1 - f)), Quaternion.Slerp(Quaternion.Slerp(cRot0, lie, 0.65f), lie, f));
                    if (f >= 1f) { landed = true; LastDropHeight = over.y - land.y + 0.14f; BodiesDropped++; SeatedCrew.Thud(land, 1f); }
                }
            }
            float dolly = clock / tEnd;
            Shot(seat + side * (5.4f - dolly * 0.6f) + tr.forward * (1.6f - dolly * 0.8f) + up * 0.55f, Vector3.Lerp(seat, land, 0.35f) + up * 0.1f, 46f);
            yield return null;
        }
        if (gr && !let) { if (!gr.On) gr.Carry(truckCols); relY = gr.HipsPos.y; gr.Release(side * 2.2f + up * 0.7f); let = true; }
        if (gunnerC && !landed)
        {
            // skipped, or still in the air: counted now (he lands on his own)
            landed = true; BodiesDropped++; LastDropHeight = Mathf.Max(0.62f, over.y - land.y + 0.14f);
            if (!gr) gunnerC.transform.SetPositionAndRotation(land, lie);
        }
        if (!seatPose && m.gunnerSeat) { seatPose = gameObject.AddComponent<SeatPose>(); seatPose.seat = m.gunnerSeat; seatPose.hL = m.gunnerHandL; seatPose.hR = m.gunnerHandR; seatPose.fL = m.gunnerFootL; seatPose.fR = m.gunnerFootR; }

        // ---- 2. the driver
        var mateT = mateGo ? mateGo.transform : null;
        if (mateT && m.doorL && !Skip())
        {
            var door = m.doorL; var left = -tr.right;
            var doorAt = door.position; var standM = Ground(doorAt + left * 0.85f - tr.forward * 0.6f);
            var startM = Ground(doorAt + left * 3.2f - tr.forward * 2.6f);
            mateT.SetPositionAndRotation(startM, Quaternion.LookRotation(Vector3.ProjectOnPlane(standM - startM, up)));
            var anim = mateT.GetComponentInChildren<Animator>(); if (anim) anim.enabled = true;
            Vector3 dStart = default; Quaternion dRot0 = default; EnemyRagdoll dr = null; bool dLet = false; float dRelY = 0;
            // (clear of the gunner, if he lies on this side: let go further along the truck, and sent that way)
            float dFwd = ClearOf(gr, doorAt + left * 1.45f + tr.forward * 0.55f, tr.forward); ProbeDriverShift = dFwd;
            var dOut = Ground(doorAt + left * 0.95f + tr.forward * (0.15f + Mathf.Min(dFwd, 0.5f))) + up * 0.9f;
            var dLand = ClearGround(doorAt + left * 1.45f + tr.forward * (0.55f + dFwd), Quaternion.LookRotation(tr.forward, up), tr) + up * 0.14f;
            var dLie = Quaternion.LookRotation(-tr.right, up) * Quaternion.Euler(-90f, 0, 15f);
            bool opened = false, shut = false, dLanded = false; clock = 0f; var drvSeat = m.driverSeat;
            if (driverC)
            {
                driverC.TakeOut(); dStart = driverC.transform.position; dRot0 = driverC.transform.rotation;
                dr = EnemyRagdoll.For(driverC.gameObject);
                if (dr)
                {
                    DriverBody = dr; dr.IgnoreWith(cc); dr.IgnoreWith(mateGo.GetComponent<Collider>());
                    dr.onLand = (r, at, v) => { if (dLanded || at.y > tr.position.y + 0.35f) return; dLanded = true; BodiesDropped++; SeatedCrew.Thud(at, Mathf.Clamp(v / 3.5f, 0.55f, 0.9f)); };
                }
            }
            cineLine = Loc.T("أحد رجالك يفتح الباب، يسحب جثة السائق ويأخذ المقود", "One of yours opens the door, drags the dead driver out and takes the wheel");
            while (clock < 3.3f && !Skip())
            {
                clock += Time.deltaTime;
                // he runs to the door
                float w = E(0f, 0.75f); SetWalk(anim, clock < 0.75f ? 1f : 0f);
                if (clock < 1.75f) mateT.position = Vector3.Lerp(startM, standM, w);
                // the door
                float o = clock < 2.25f ? E(0.7f, 0.95f) : 1f - E(2.25f, 2.45f);
                door.localRotation = Quaternion.Euler(0, 68f * o, 0);
                if (m.doorHoleL) m.doorHoleL.gameObject.SetActive(o > 0.05f);
                if (!opened && clock > 0.72f) { opened = true; SeatedCrew.DoorSound(doorAt, false); }
                if (!shut && clock > 2.42f) { shut = true; SeatedCrew.DoorSound(doorAt, true); }
                // the dead driver dragged out and dropped
                if (driverC && dr)
                {
                    // dragged out by the collar: his chest out of the door, his legs trailing after it; dropped on the road
                    if (clock >= 0.95f && !dLet && !dr.On) { dr.Carry(truckCols); dStart = dr.ChestPos; dRot0 = dr.ChestRot; }
                    if (dr.On && !dLet)
                    {
                        float v = E(0.95f, 1.4f);
                        dr.MoveCarry(Vector3.Lerp(dStart, dOut + up * 0.35f, v), Quaternion.Slerp(dRot0, dLie * Quaternion.Euler(70f, 0, 0), v * 0.5f));
                        if (clock >= 1.4f) { dLet = true; dRelY = dr.HipsPos.y; dr.Release(left * 1.15f + tr.forward * (0.25f + dFwd * 0.6f) + up * 0.2f); }
                    }
                }
                else if (driverC)
                {
                    if (clock < 1.35f) { float v = E(0.95f, 1.35f); driverC.transform.SetPositionAndRotation(Vector3.Lerp(dStart, dOut, v), Quaternion.Slerp(dRot0, dLie, v * 0.5f)); }
                    else if (!dLanded)
                    {
                        float f = Mathf.Clamp01((clock - 1.35f) / 0.38f);
                        driverC.transform.SetPositionAndRotation(Vector3.Lerp(dOut, dLand, f) + up * ((dOut.y - dLand.y) * (1 - f * f) - (dOut.y - dLand.y) * (1 - f)), Quaternion.Slerp(Quaternion.Slerp(dRot0, dLie, 0.5f), dLie, f));
                        if (f >= 1f) { dLanded = true; BodiesDropped++; SeatedCrew.Thud(dLand, 0.9f); }
                    }
                }
                // he gets in, quickly
                if (clock >= 1.75f && clock < 2.25f && drvSeat)
                {
                    float g = E(1.75f, 2.2f);
                    mateT.SetPositionAndRotation(Vector3.Lerp(standM, drvSeat.position, g) + up * Mathf.Sin(g * Mathf.PI) * 0.12f, Quaternion.Slerp(mateT.rotation, drvSeat.rotation, g));
                }
                float k = clock / 3.3f;
                Shot(doorAt + left * (4.1f - k * 0.5f) + tr.forward * (3.4f - k * 0.4f) + up * 0.45f, doorAt + left * 0.6f - tr.forward * 0.2f + up * 0.05f, 44f);
                yield return null;
            }
            if (dr && !dLet) { if (!dr.On) dr.Carry(truckCols); dr.Release(left * 1.15f + up * 0.2f); dLet = true; }
            if (driverC && !dLanded) { dLanded = true; if (!dr) driverC.transform.SetPositionAndRotation(dLand, dLie); BodiesDropped++; }
            door.localRotation = Quaternion.identity; if (m.doorHoleL) m.doorHoleL.gameObject.SetActive(false);
            SetWalk(anim, 0f);
        }
        else if (driverC)
        {
            driverC.TakeOut();
            var dr = EnemyRagdoll.For(driverC.gameObject);
            var dAt = tr.position - tr.right * 1.9f + tr.forward * 0.6f; ProbeDriverShift = ClearOf(gr, dAt, tr.forward); dAt += tr.forward * ProbeDriverShift;       // not on the gunner
            if (dr) { DriverBody = dr; driverC.transform.position = Ground(dAt) + up * 0.05f; dr.Activate(Vector3.zero, dr.HipsPos, -tr.right * 0.5f); }
            else driverC.transform.SetPositionAndRotation(Ground(tr.position - tr.right * 2.2f + tr.forward * 0.6f) + up * 0.14f, Quaternion.LookRotation(tr.forward) * Quaternion.Euler(-90f, 0, 0));
        }
        if (Skip()) CineSkips++;

        // ---- 3. the truck is ours: the gun where the gunner left it
        t.Commandeer(mateGo, true);
        { var sp = GetComponent<SeatPose>(); if (sp) Destroy(sp); }                                    // behind the sight now: his body hidden
        hidden.Clear(); foreach (var r in GetComponentsInChildren<Renderer>()) if (r.enabled) { r.enabled = false; hidden.Add(r); }
        yaw = Mathf.DeltaAngle(0, m.yaw.localEulerAngles.y); pitch = 8f; shownYaw = yaw; shownUp = pitch;
        ammo = Capacity; boxes = tk.AntiAircraft ? 3 : 2; reloadUntil = 0;
        Cine = false; cineLine = "";
        Report = $"mounted at {Time.time:F0} s after a {Time.time - cineT0:F1} s cinematic, driver {(mateAi ? mateAi.name : "none")}";
        Debug.Log("[mounted] " + Report);
    }

    static void SetWalk(Animator a, float v)
    {
        if (!a) return;
        foreach (var p in a.parameters)
            if (p.type == AnimatorControllerParameterType.Float && (p.name == "VelZ" || p.name == "Speed" || p.name == "Forward" || p.name == "MoveSpeed")) a.SetFloat(p.name, v * (p.name == "VelZ" ? 1f : 4f));
            else if (p.type == AnimatorControllerParameterType.Bool && p.name == "Crouch") a.SetBool(p.name, false);
    }

    public void Dismount() => GetOff(false);
    void Eject() => GetOff(true);

    void GetOff(bool thrown)
    {
        if (!On) return;
        On = OwnsCamera = false; cabFist.Destroy();
        if (thrown) Ejects++; else Dismounts++;
        Vector3 at = transform.position;
        if (tk)
        {
            var side = -tk.transform.right;          // down on the left, by the gunner's seat
            at = Ground(tk.transform.position + side * 2.3f - tk.transform.forward * 1.2f);
            var mt = tk.Wrecked ? null : tk.Release();
            if (mateAi)
            {
                var seat = mateAi.GetComponent<SeatedCrew>(); if (seat) Destroy(seat); mateAi.AtWheel = false;
                mateAi.transform.SetParent(null, true);
                var mAt = Ground(tk.transform.position + side * 2.3f + tk.transform.forward * 0.6f);
                mateAi.transform.SetPositionAndRotation(mAt, Quaternion.LookRotation(tk.transform.forward));
                var an = mateAi.GetComponentInChildren<Animator>(); if (an) an.enabled = true;
                mateAi.enabled = true; mateAi.WarpTo(mAt, tk.transform.forward);
                foreach (var g in mateGuns) if (g) g.SetActive(true);
                if (thrown) mateAi.TakeDamage(50f);
            }
        }
        mateAi = null; mateGuns.Clear();
        transform.position = at + Vector3.up * 0.05f;
        if (cc) cc.enabled = true; if (pc) pc.enabled = true;
        if (wc) { wc.frozen = false; if (wc.View) wc.View.visible = wc.FirstPersonBody; }
        { var sp = GetComponent<SeatPose>(); if (sp) Destroy(sp); }
        foreach (var r in hidden) if (r) r.enabled = true; hidden.Clear();
        if (cam) cam.fieldOfView = fov0 > 1 ? fov0 : cam.fieldOfView;
        if (thrown && ph) ph.Damage(35f, at + Vector3.up);
        Report = $"{(thrown ? "thrown off" : "got down")} at {Time.time:F0} s, {Rounds} rounds, {Kills} killed";
        Debug.Log("[mounted] " + Report);
        tk = null;
    }

    static Vector3 Ground(Vector3 p) => Physics.Raycast(p + Vector3.up * 2.5f, Vector3.down, out var h, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? h.point : p;
    /// <summary>Where a body can lie: the ground at 'p' if a man's length is clear there, else the nearest clear spot round it.</summary>
    /// <summary>How far along 'fwd' a body put down at p must go for the one already lying there to be 1.5 m from its
    /// middle, any part of him (1.2 m at most: by the truck's nose).</summary>
    static float ClearOf(EnemyRagdoll lying, Vector3 p, Vector3 fwd)
    {
        if (!lying) return 0f;
        var parts = lying.GetComponentsInChildren<Rigidbody>(); float s = 0f;
        for (; s < 1.19f; s += 0.2f)
        {
            bool near = false; var q = p + fwd * s;
            foreach (var b in parts) { var d = b.position - q; d.y = 0; if (d.sqrMagnitude < 1.5f * 1.5f) { near = true; break; } }
            if (!near) break;
        }
        return Mathf.Min(s, 1.2f);
    }

    static Vector3 ClearGround(Vector3 p, Quaternion lie, Transform truck)
    {
        for (float r = 0; r <= 2.4f; r += 0.4f)
            for (int i = 0; i < (r == 0 ? 1 : 8); i++)
            {
                var q = Ground(p + Quaternion.Euler(0, i * 45f, 0) * Vector3.forward * r);
                if (truck && Mathf.Abs(q.y - truck.position.y) > 0.35f) continue;      // the road he stands on, not down off the kerb or the sea wall
                if (Clearance.Fits(q, lie, new Vector3(0.3f, 0.25f, 0.95f), new Vector3(0, 0.25f, 0), truck)) return q;
            }
        return Ground(p);
    }

    // ---------------------------------------------------------------------------------------------------------
    void Aim()
    {
        Vector2 d = probeLook; probeLook = Vector2.zero;
        var rig = FindAnyObjectByType<ThirdPersonCamera>(); float sens = rig ? rig.mouseSensitivity : 0.12f;
        if (!GameStart.MenuOpen)
        {
            if (Mouse.current != null) d += Mouse.current.delta.ReadValue() * sens * (zoom > 0.5f ? 0.45f : 1f);
            if (Gamepad.current != null) d += Gamepad.current.rightStick.ReadValue() * 110f * Time.deltaTime;
        }
        yaw += d.x; pitch = Mathf.Clamp(pitch + d.y, -8f, tk.AntiAircraft ? 82f : 60f);
        bool look = !GameStart.MenuOpen && ((Mouse.current != null && Mouse.current.rightButton.isPressed) || (Gamepad.current != null && Gamepad.current.leftTrigger.ReadValue() > 0.5f));
        zoom = Mathf.MoveTowards(zoom, look ? 1f : 0f, Time.deltaTime * 5f);
    }

    void LateUpdate()
    {
        if (!On || !tk || cam == null || Cine || MissionDirector.CineCam) return;
        var m = tk.Model;
        // round on its pedestal; where the cab is in the way it rises over it and comes down again (GunClearance)
        // the traverse goes on only as far as the elevation already clears: coming round to the cab, the barrels rise
        // first and then go over it; past it, they come down to where they are laid
        float dt = Time.deltaTime, step = Mathf.Clamp(Mathf.DeltaAngle(shownYaw, yaw), -150f * dt, 150f * dt);
        float next = shownYaw + step, ahead = shownYaw + Mathf.Sign(step) * 12f;
        float needNow = Mathf.Max(GunClearance.MinUp(m, next), Mathf.Abs(step) > 1e-4f ? GunClearance.MinUp(m, ahead) : -90f);
        if (shownUp >= GunClearance.MinUp(m, next) - 0.25f) shownYaw = next;                   // clear: turn
        float want = Mathf.Max(pitch, needNow, GunClearance.MinUp(m, shownYaw));
        shownUp = Mathf.MoveTowards(shownUp, want, (want > shownUp ? 200f : 120f) * dt);
        if (want > pitch) GunClearance.Lift(m, shownYaw, pitch);                               // counted for the probes
        m.yaw.localRotation = Quaternion.Euler(0, shownYaw, 0); m.cradle.localRotation = Quaternion.Euler(-shownUp, 0, 0);
        GunClearance.Sway(m, Time.deltaTime);                                  // the truck rocking on its springs as it fires
        if (ProbeFree) return;
        // the player is where the gunner sat (that is where they shoot at)
        if (m.gunnerSeat) transform.SetPositionAndRotation(m.gunnerSeat.position, Quaternion.LookRotation(Vector3.ProjectOnPlane(m.yaw.forward, Vector3.up).normalized + Vector3.forward * 1e-4f));
        // the camera behind the sight, with the gun; it shakes as the gun fires
        shake = Mathf.MoveTowards(shake, 0f, Time.deltaTime * 6f);
        var jitter = Quaternion.Euler(Random.Range(-1f, 1f) * shake * 0.6f, Random.Range(-1f, 1f) * shake * 0.4f, 0);
        var eye = m.eye ? m.eye : m.cradle;
        cam.transform.SetPositionAndRotation(eye.position + Random.insideUnitSphere * shake * 0.006f, eye.rotation * jitter);
        cam.fieldOfView = Mathf.Lerp(fov0 > 1 ? fov0 : 60f, 24f, zoom);
        // the near plane where the gun needs it, not the 2 cm of the first-person rifle: the eye is in the gunner's
        // place, inside his seat - with 2 cm the seat's own faces drew across the picture laid ahead over the cab (a dark
        // band over the top and grey blobs in the sky). At 20 cm all of that is gone and the sight (further off) is whole;
        // the fist (CabFist) never comes nearer than 30 cm. ThirdPersonCamera sets its own again on getting down.
        cam.nearClipPlane = NearOnGun;
        cabFist.Pose(cam, m.body);                                              // the left fist on the roof, after the camera
    }

    // ---------------------------------------------------------------------------------------------------------
    void Fire()
    {
        float now = Time.time; var m = tk.Model;
        bool reload = !GameStart.MenuOpen && ((Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame) || (Gamepad.current != null && Gamepad.current.buttonNorth.wasPressedThisFrame));
        if (now < reloadUntil) return;
        if (reloadUntil > 0) { reloadUntil = 0; ammo = Capacity; }
        if ((reload && ammo < Capacity || ammo <= 0) && boxes > 0) { boxes--; Reloads++; reloadUntil = now + (tk.AntiAircraft ? 5.5f : 4.5f); return; }
        bool trigger = probeFire || (!GameStart.MenuOpen && ((Mouse.current != null && Mouse.current.leftButton.isPressed) || (Gamepad.current != null && Gamepad.current.rightTrigger.ReadValue() > 0.5f)));
        if (!trigger || ammo <= 0 || now < nextShot) return;
        nextShot = now + Interval; ammo--; Rounds++; barrel = !barrel;
        var mz = barrel ? m.muzzleA : m.muzzleB;
        // where the sight is laid: the first thing along its line that is not this truck or the player
        var origin = cam.transform.position; var dir = cam.transform.forward;
        dir = (dir + Random.insideUnitSphere * 0.0035f).normalized;     // a heavy gun on a truck: a little dispersion
        var hits = Physics.RaycastAll(origin, dir, 1500f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance);
        RaycastHit hit = default; bool any = false;
        foreach (var h in hits) { if (h.collider.transform.IsChildOf(tk.transform) || h.collider.transform.IsChildOf(transform)) continue; hit = h; any = true; break; }
        var end = any ? hit.point : origin + dir * 1500f; var shotDir = (end - mz.position).normalized;
        CombatFx.Muzzle(mz.position, m.cradle.forward, true, false);
        CombatFx.Tracer(mz.position, end, true, true);
        CombatAudio.Shot(tk.AntiAircraft ? CombatAudio.Hmg : CombatAudio.Heavy, mz.position, true);
        shake = Mathf.Min(1f, shake + 0.35f); GunClearance.Kick(m);
        if (!any) return;
        // the round: a direct hit, then its burst (23 mm and 14.5 mm high explosive)
        var e = hit.collider.GetComponentInParent<EnemyAI>();
        if (e && !e.IsDead) { e.HitByBlast(260f, hit.point - shotDir * 0.3f); HitsOnMen++; if (e.IsDead) Kills++; }
        else
        {
            var dm = hit.collider.GetComponentInParent<Damageable>();
            if (dm && !(dm is EnemyAI)) dm.Hit(tk.AntiAircraft ? 150f : 110f, hit.point, shotDir);
            else if (CarDamage.Hit(hit, shotDir, true) == CarDamage.None) CombatFx.Impact(hit, shotDir, true);
        }
        CombatFx.Muzzle(hit.point + hit.normal * 0.15f, hit.normal, true, false);                 // the burst's flash
        float radius = tk.AntiAircraft ? 2.8f : 1.8f;
        for (int i = EnemyAI.All.Count - 1; i >= 0; i--)
        {
            var x = EnemyAI.All[i]; if (!x || x.IsDead || x == e) continue;
            float d = Vector3.Distance(x.transform.position + Vector3.up * 0.9f, hit.point); if (d > radius) continue;
            x.HitByBlast(Mathf.Lerp(120f, 25f, d / radius), hit.point);
            HitsOnMen++; if (x.IsDead) Kills++;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    void OnGUI()
    {
        if (GameStart.MenuOpen) return;
        float w = Screen.width, h = Screen.height, u = h / 1080f;
        var st = UiKit.StHudSmall; if (st == null) return;
        if (!On)
        {
            if (prompt.Length == 0) return;
            var r = new Rect(w * 0.5f - 300 * u, h * 0.62f, 600 * u, 40 * u);
            UiKit.LabelShadow(r, UiKit.ShapeIfArabic(prompt), Centered(st, 26 * u), new Color(1f, 0.92f, 0.7f));
            return;
        }
        if (Cine)
        {
            float bar = h * 0.11f;
            UiKit.Fill(new Rect(0, 0, w, bar), Color.black, 0f); UiKit.Fill(new Rect(0, h - bar, w, bar), Color.black, 0f);
            UiKit.LabelShadow(new Rect(0, h - bar + 10 * u, w, 40 * u), UiKit.ShapeIfArabic(cineLine), Centered(st, 26 * u), new Color(1f, 0.95f, 0.85f));
            UiKit.LabelShadow(new Rect(w - 360 * u, h - 40 * u, 340 * u, 30 * u), UiKit.ShapeIfArabic(Loc.T("[مسافة] تخطٍّ", "[Space] Skip")), Centered(st, 18 * u), new Color(1f, 1f, 1f, 0.6f));
            return;
        }
        // the sight: the collimator ring and its cross (bigger through the sight)
        float R = Mathf.Lerp(90f, 220f, zoom) * u; var c = new Vector2(w * 0.5f, h * 0.5f);
        var col = new Color(1f, 0.55f, 0.15f, 0.85f);
        Ring(c, R, 2f * u, col); Ring(c, R * 0.5f, 1.5f * u, new Color(col.r, col.g, col.b, 0.55f));
        UiKit.Fill(new Rect(c.x - R, c.y - u, R * 0.75f, 2 * u), col, 0f); UiKit.Fill(new Rect(c.x + R * 0.25f, c.y - u, R * 0.75f, 2 * u), col, 0f);
        UiKit.Fill(new Rect(c.x - u, c.y + R * 0.25f, 2 * u, R * 0.75f), col, 0f); UiKit.Fill(new Rect(c.x - 2 * u, c.y - 2 * u, 4 * u, 4 * u), col, 0f);
        // the panel: the gun, rounds, boxes, the driver
        string gun = tk.AntiAircraft ? "ZU-23-2" : "KPV 14.5";
        string rounds = Time.time < reloadUntil ? Loc.T("تلقيم صناديق جديدة...", "Loading new boxes...") : Loc.T($"الطلقات {ammo}/{Capacity}", $"Rounds {ammo}/{Capacity}");
        // your part: the gunner; his: the wheel (what he is doing now)
        string who = mateAi ? mateAi.DisplayName : "";
        string ds = tk.DriveState;
        string drv = !tk.Mate ? Loc.T("أنت الرامي · لا سائق - العربة ثابتة", "You're the gunner · no driver - the truck stands")
            : ds.StartsWith("contact") ? Loc.T($"أنت الرامي · السائق {who}: اشتباك - متوقف لتثبيت الرماية", $"You're the gunner · driver {who}: contact - holding for your aim")
            : ds.StartsWith("a man") ? Loc.T($"أنت الرامي · السائق {who}: يكبح - أحد رجالنا أمام العربة", $"You're the gunner · driver {who}: braking - one of ours ahead")
            : ds.StartsWith("there") ? Loc.T($"أنت الرامي · السائق {who}: وصلنا - متوقف", $"You're the gunner · driver {who}: there - holding")
            : ds.StartsWith("turning") ? Loc.T($"أنت الرامي · السائق {who}: يستدير ليعطيهم المؤخرة", $"You're the gunner · driver {who}: turning the tail to them")
            : ds.StartsWith("in position") ? Loc.T($"أنت الرامي · السائق {who}: في الموقع - المؤخرة نحوهم", $"You're the gunner · driver {who}: in position - tail on them")
            : ds.StartsWith("halted") ? Loc.T($"أنت الرامي · السائق {who}: متوقف بأمرك", $"You're the gunner · driver {who}: stopped on your order")
            : Loc.T($"أنت الرامي · السائق {who}: يتقدّم", $"You're the gunner · driver {who}: pushing on");
        var panel = new Rect(w * 0.5f - 330 * u, h - 150 * u, 660 * u, 120 * u);
        UiKit.Fill(panel, new Color(0, 0, 0, 0.45f), 0f);
        var s1 = Centered(st, 24 * u);
        UiKit.LabelShadow(new Rect(panel.x, panel.y + 6 * u, panel.width, 30 * u), gun + "   " + UiKit.ShapeIfArabic(rounds) + "   " + UiKit.ShapeIfArabic(Loc.T($"صناديق {boxes}", $"Boxes {boxes}")), s1, Color.white);
        UiKit.LabelShadow(new Rect(panel.x, panel.y + 42 * u, panel.width, 30 * u), UiKit.ShapeIfArabic(drv), s1, new Color(0.85f, 0.95f, 0.8f));
        UiKit.LabelShadow(new Rect(panel.x, panel.y + 80 * u, panel.width, 30 * u), UiKit.ShapeIfArabic(Loc.T("[E] نزول   [R] تلقيم   [الزر الأيمن] المنظار   [F] ضربة على السقف", "[E] Get down   [R] Reload   [RMB] Sight   [F] Bang the roof")), Centered(st, 20 * u), new Color(1f, 1f, 1f, 0.75f));
        if (Time.time < fistUntil) UiKit.LabelShadow(new Rect(panel.x, panel.y - 44 * u, panel.width, 36 * u), UiKit.ShapeIfArabic(fistLine), Centered(st, 28 * u), new Color(1f, 0.85f, 0.55f, Mathf.Clamp01((fistUntil - Time.time) * 2f)));
    }

    static GUIStyle Centered(GUIStyle s, float size) => new GUIStyle(s) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(size) };

    static void Ring(Vector2 c, float r, float thick, Color col)
    {
        int n = 48;
        for (int i = 0; i < n; i++)
        {
            float a = i / (float)n * Mathf.PI * 2; var p = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
            UiKit.Fill(new Rect(p.x - thick, p.y - thick, thick * 2, thick * 2), col, 0f);
        }
    }
}
