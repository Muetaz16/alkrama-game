using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

// Scripted test run so the game can be checked without a person at the keyboard.
// Only active when the player is started with -autotest; it walks, runs, sprints, strafes, crouches
// and jumps, saves screenshots to ../unity_shots/ and a log of positions, then quits.
public class AutoTest : MonoBehaviour
{
    PlayerController player; float startYaw; Vector3 startPos;
    ThirdPersonCamera cam;
    StreamWriter log;
    string outDir;

    void Start()
    {
        if (!System.Environment.CommandLine.Contains("-autotest")) { enabled = false; return; }
        player = FindFirstObjectByType<PlayerController>();
        cam = FindFirstObjectByType<ThirdPersonCamera>();
        player.externalInput = true; cam.externalInput = true;
        // nobody at the mouse or keyboard may steer or fire during the run (a click in the window used to empty half a magazine)
        var wc0 = player.GetComponent<WeaponController>(); if (wc0) wc0.externalInput = true; startYaw = player.yaw; startPos = player.transform.position;
        outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../unity_shots_hdrp"));
        if (!Application.isEditor) outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_hdrp"));
        Directory.CreateDirectory(outDir);
        log = new StreamWriter(Path.Combine(outDir, "autotest.log"));
        Application.wantsToQuit += () => { try { string st = System.Environment.StackTrace.Replace("\n", " | "); Debug.Log($"[quit] asked at {Time.realtimeSinceStartup:F0} s by: {st.Substring(0, Mathf.Min(900, st.Length))}"); } catch { } return true; }; Application.focusChanged += f => Debug.Log($"[focus] {(f ? "back" : "lost")} at {Time.realtimeSinceStartup:F0} s");      // (runs end part-way and cleanly: a script's Quit shows its caller, a window closed from outside shows none)
        ViewModel.WrapDebugOn = true;      // (the fingers' words, written into this log at the framing shots)
        log.WriteLine($"loaded after {Time.realtimeSinceStartup:F1} s, {SystemInfo.graphicsDeviceName}, {Screen.width}x{Screen.height}{(PlayerController.LegacyGait ? ", LEGACY GAIT" : "")}{(PlayerController.GaitScale != 1f ? $", gait scale {PlayerController.GaitScale}" : "")}"); log.Flush();
        StartCoroutine(Run());
    }

    IEnumerator Step(string name, Vector2 move, float secs, bool sprint = false, bool walk = false, bool crouch = false, float turn = 0f)
    {
        player.moveInput = move; player.sprint = sprint; player.walk = walk; player.crouch = crouch;
        var start = player.transform.position; int frames = 0; float t0 = Time.realtimeSinceStartup, worst = 0;
        var anim = player.GetComponentInChildren<Animator>();
        FindFeet(anim);
        slipDist = slipTime = strideDist = 0; slipFrom = Time.time + Mathf.Min(0.5f, secs * 0.4f); slipOn = true;      // not while he is still getting up to speed
        travel = new Vector3(move.x, 0, move.y);
        swayMin = capMin = 1e9f; swayMax = capMax = -1e9f; yawMin = 1e9f; yawMax = -1e9f; swayStart = start; swaySide = player.transform.right;
        for (float t = 0; t < secs; t += Time.deltaTime)
        {
            frames++; worst = Mathf.Max(worst, Time.unscaledDeltaTime);
            cam.lookDelta = new Vector2(turn * Time.deltaTime, 0);
            yield return null;
        }
        slipOn = false;
        var moved = Vector3.Distance(start, player.transform.position);
        var clip = anim.GetCurrentAnimatorClipInfo(0);
        log.WriteLine($"{name}: {frames / Mathf.Max(0.01f, Time.realtimeSinceStartup - t0):F0} fps (worst frame {worst * 1000:F0} ms), moved {moved:F2} m in {secs}s ({moved / secs:F2} m/s), foot slip {(slipTime > 0 ? slipDist / slipTime : 0):F2} m/s, grounded {player.GetComponent<CharacterController>().isGrounded}, pos {player.transform.position}, clip {(clip.Length > 0 ? clip[0].clip.name : "-")}"
            + (swayMax > swayMin ? $", body sways {(swayMax - swayMin) * 100:F0} cm side to side (hips yaw {yawMin:F0}..{yawMax:F0} deg), capsule weaves {(capMax - capMin) * 100:F0} cm" : ""));
        log.Flush();
    }
    // Back to the start point, facing so that the way he is about to move is clear of anything for the whole run
    // (capsule cast) and the ground there is level: the step then measures his legs, not a bench he runs into.
    IEnumerator Open(Vector2 move, float secs, float speed)
    {
        var cc = player.GetComponent<CharacterController>();
        float dist = speed * secs + 3f, r = cc ? cc.radius : 0.35f, h = cc ? cc.height : 1.8f; float pick = startYaw; bool found = false;
        for (int k = 0; k < 36 && !found; k++)
        {
            float y = startYaw + k * 10f; var d = Quaternion.Euler(0, y, 0) * new Vector3(move.x, 0, move.y).normalized;
            var p0 = startPos + Vector3.up * (r + 0.25f); var p1 = startPos + Vector3.up * (h - r);
            if (Physics.CapsuleCast(p0, p1, r + 0.1f, d, dist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
            bool level = true;
            for (float s = 2f; s <= dist && level; s += 2f)
                level = Physics.Raycast(startPos + d * s + Vector3.up * 2f, Vector3.down, out var g, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && Mathf.Abs(g.point.y - startPos.y) < 0.25f;
            if (level) { pick = y; found = true; }
        }
        player.moveInput = Vector2.zero; player.sprint = player.walk = player.crouch = false;
        if (cc) cc.enabled = false; player.transform.SetPositionAndRotation(startPos, Quaternion.Euler(0, pick, 0)); if (cc) cc.enabled = true;
        player.yaw = pick; cam.yaw = pick;
        if (!found) log.WriteLine($"(no clear {dist:F0} m run from the start for {move}: measured anyway)");
        yield return new WaitForSeconds(1.0f);
    }

    // How far the body swings side to side over the capsule while he runs, and how far the capsule itself
    // weaves off a straight line (a runner's hips move a few centimetres; anything big looks like a drunk zig-zag).
    float swayMin, swayMax, capMin, capMax, yawMin, yawMax; Vector3 swayStart, swaySide; Transform hipsT;

    // Foot slip: how fast a foot that is on the ground slides over it (0 = planted, as a real foot is).
    // Measured after the animator has posed the body, on the toe joint: the ball of the foot stays where it
    // is put from foot-flat to toe-off, while the ankle travels as the foot rolls over it. A foot is on the
    // ground while that joint is within 2 cm of where it sits standing still AND it is travelling backwards
    // relative to the body (the swinging foot also passes low, but going forwards).
    void FindFeet(Animator anim)
    {
        if (footL) return;
        footL = anim.GetBoneTransform(HumanBodyBones.LeftToes); footR = anim.GetBoneTransform(HumanBodyBones.RightToes);
        if (!footL || !footR) { footL = anim.GetBoneTransform(HumanBodyBones.LeftFoot); footR = anim.GetBoneTransform(HumanBodyBones.RightFoot); }
    }
    // The same samples give the stride speed: how fast the planted foot goes back under the body, which is
    // the ground speed the clips were made for.
    Transform footL, footR; Vector3 prevL, prevR, prevLl, prevRl, travel; float slipDist, slipTime, strideDist, slipFrom, ankleRest = -1; bool slipOn, slipPrev;
    void LateUpdate()
    {
        if (!footL || !footR) return;
        var pt = player.transform; Vector3 l = footL.position, r = footR.position, ll = pt.InverseTransformPoint(l), rl = pt.InverseTransformPoint(r);
        float ground = pt.position.y, dt = Time.deltaTime;
        if (ankleRest < 0 && player.Speed < 0.01f && Time.timeSinceLevelLoad > 1f) ankleRest = Mathf.Min(l.y, r.y) - ground;
        if (slipOn && slipPrev && Time.time >= slipFrom && ankleRest >= 0 && dt > 0)
        {
            float lim = ground + ankleRest + 0.02f;
            var dirL = travel.sqrMagnitude > 0.01f ? travel.normalized : Vector3.zero;       // body-space direction of travel
            void Foot(Vector3 w, Vector3 pw, Vector3 loc, Vector3 ploc)
            {
                if (w.y > lim) return;
                var dl = loc - ploc; dl.y = 0;
                if (dirL != Vector3.zero && Vector3.Dot(dl, dirL) >= 0) return;               // going forwards: it is swinging, not planted
                var d = w - pw; d.y = 0;
                slipDist += d.magnitude; strideDist += dirL != Vector3.zero ? -Vector3.Dot(dl, dirL) : 0; slipTime += dt;
            }
            Foot(l, prevL, ll, prevLl); Foot(r, prevR, rl, prevRl);
        }
        if (slipOn && Time.time >= slipFrom)
        {
            if (!hipsT) hipsT = player.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Hips);
            if (hipsT)
            {
                float side = pt.InverseTransformPoint(hipsT.position).x; swayMin = Mathf.Min(swayMin, side); swayMax = Mathf.Max(swayMax, side);
                float yaw = Mathf.DeltaAngle(pt.eulerAngles.y, hipsT.eulerAngles.y); yawMin = Mathf.Min(yawMin, yaw); yawMax = Mathf.Max(yawMax, yaw);
            }
            float c = Vector3.Dot(pt.position - swayStart, swaySide); capMin = Mathf.Min(capMin, c); capMax = Mathf.Max(capMax, c);
        }
        prevL = l; prevR = r; prevLl = ll; prevRl = rl; slipPrev = slipOn;
    }

    // The clips' own ground speeds: hold the body still, drive the animator by hand to each clip set and
    // watch how fast the planted foot travels back under the body.
    IEnumerator Calibrate()
    {
        var anim = player.GetComponentInChildren<Animator>();
        FindFeet(anim);
        player.moveInput = Vector2.zero; yield return new WaitForSeconds(0.5f);
        player.enabled = false;
        var sets = new (string name, Vector2 v, bool crouch)[] {
            ("walk fwd", new Vector2(0, PlayerController.WalkSpeed), false), ("run fwd", new Vector2(0, PlayerController.RunSpeed), false), ("sprint fwd", new Vector2(0, PlayerController.SprintSpeed), false),
            ("walk back", new Vector2(0, -PlayerController.WalkSpeed), false), ("run back", new Vector2(0, -PlayerController.RunSpeed), false),
            ("walk left", new Vector2(-PlayerController.WalkSpeed, 0), false), ("run left", new Vector2(-PlayerController.RunSpeed, 0), false),
            ("crouch fwd", new Vector2(0, PlayerController.CrouchSpeed), true), ("crouch left", new Vector2(-PlayerController.CrouchSpeed, 0), true) };
        foreach (var (name, v, crouch) in sets)
        {
            anim.SetBool("Crouch", crouch); anim.SetBool("Grounded", true); anim.SetFloat("AnimSpeed", 1f);
            for (float t = 0; t < 0.6f; t += Time.deltaTime) { anim.SetFloat("VelX", v.x); anim.SetFloat("VelZ", v.y); yield return null; }
            travel = new Vector3(v.x, 0, v.y); slipDist = slipTime = strideDist = 0; slipFrom = 0; slipOn = true;
            for (float t = 0; t < 2.4f; t += Time.deltaTime) { anim.SetFloat("VelX", v.x); anim.SetFloat("VelZ", v.y); yield return null; }
            slipOn = false;
            log.WriteLine($"clip pace {name}: laid out at {v.magnitude:F2} m/s, planted foot travels {(slipTime > 0 ? strideDist / slipTime : 0):F2} m/s ({slipTime:F1} s of ground contact)");
        }
        anim.SetBool("Crouch", false); anim.SetFloat("VelX", 0); anim.SetFloat("VelZ", 0);
        player.enabled = true; log.Flush();
        yield return new WaitForSeconds(0.5f);
    }

    IEnumerator KeepCombat(WeaponController g) { while (g) { if (g.View) g.View.combatAt = Time.time; yield return null; } }
    IEnumerator Shot(string file)
    {
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(outDir, file));
        yield return null;
    }

    // A second camera a hand's breadth to the side of the weapon, for a close look at the hands (trigger
    // finger, knife grip, the hand on the charging handle) that the player's own view hides behind the gun.
    // from / at are in the player camera's space.
    static readonly Vector3 GripFrom = new(0.4f, -0.1f, 0.3f), GripAt = new(0.08f, -0.2f, 0.36f);
    static readonly Vector3 KnifeFrom = new(0.46f, -0.04f, 0.42f), KnifeAt = new(0.14f, -0.17f, 0.38f);
    IEnumerator Inspect(string file, Vector3 from, Vector3 at)
    {
        yield return new WaitForEndOfFrame();
        GameObject go = null; RenderTexture rt = null; Texture2D tex = null;
        try
        {
            var main = Camera.main; var mt = main.transform;
            go = new GameObject("Inspect camera"); var c = go.AddComponent<Camera>();
            c.CopyFrom(main); c.fieldOfView = 36f; c.nearClipPlane = 0.02f; c.enabled = false; c.cullingMask |= (1 << ViewModel.GunLayer) | (1 << ViewModel.ArmsLayer);      // (the gun and the arms are on the gun camera's layers now)
            go.transform.position = mt.TransformPoint(from);
            go.transform.rotation = Quaternion.LookRotation(mt.TransformPoint(at) - go.transform.position, mt.up);
            // a lamp at the lens for the close looks: the hands' own key is on the far side of the gun from here, and the hand came out as a black shape
            var lamp = new GameObject("inspect lamp").AddComponent<Light>(); lamp.type = LightType.Point; lamp.range = 1.4f; lamp.intensity = 0.3f; lamp.shadows = LightShadows.None;
            lamp.cullingMask = (1 << ViewModel.GunLayer) | (1 << ViewModel.ArmsLayer); lamp.transform.position = go.transform.position + mt.up * 0.15f;
            rt = new RenderTexture(1280, 720, 24); c.targetTexture = rt; c.Render(); Destroy(lamp.gameObject);
            RenderTexture.active = rt; tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(outDir, file), tex.EncodeToPNG());
            c.targetTexture = null;
        }
        catch (System.Exception e) { log.WriteLine($"inspect {file}: failed ({e.Message})"); }
        if (rt) Destroy(rt); if (tex) Destroy(tex); if (go) Destroy(go);
        yield return null;
    }

    // both hands on the AK from every side: the firing hand from its own side, from the other side (where the thumb
    // comes round) and from below; the support hand from below and from its side
    IEnumerator GripPictures(string tag)
    {
        yield return Inspect($"grip_{tag}_right_out.png", new Vector3(0.32f, -0.12f, 0.2f), new Vector3(0.05f, -0.2f, 0.26f));
        yield return Inspect($"grip_{tag}_right_in.png", new Vector3(-0.22f, -0.1f, 0.24f), new Vector3(0.06f, -0.2f, 0.26f));
        yield return Inspect($"grip_{tag}_right_under.png", new Vector3(0.12f, -0.5f, 0.3f), new Vector3(0.06f, -0.2f, 0.26f));
        yield return Inspect($"grip_{tag}_left_under.png", new Vector3(0.0f, -0.48f, 0.42f), new Vector3(0.03f, -0.14f, 0.56f));
        yield return Inspect($"grip_{tag}_left_out.png", new Vector3(-0.3f, -0.14f, 0.5f), new Vector3(0.03f, -0.13f, 0.58f));
        yield return Inspect($"grip_{tag}_left_far.png", new Vector3(0.34f, -0.1f, 0.5f), new Vector3(0.03f, -0.13f, 0.58f));
        // along the barrel from in front of the hand: the section of the handguard with the fingers round it
        var gv = player.GetComponent<WeaponController>().View;
        var hg = gv.SupportGripCamSpace();
        yield return Inspect($"grip_{tag}_left_front.png", hg + new Vector3(0.0f, -0.035f, 0.42f), hg);
        var pg = gv.FiringGripCamSpace();
        yield return Inspect($"grip_{tag}_right_below.png", pg + new Vector3(0.02f, -0.16f, 0.05f), pg);
    }

    // a rifle of the first slot (1 AK-74, 2 FAL) fired, reloaded with rounds left and from empty: its magazine out and
    // in, its handle racked, shots of each
    IEnumerator RifleDrill(WeaponController gun, int kind, string tag)
    {
        HeroRoster.Rifle = kind; gun.ApplyLoadout(); yield return null;
        gun.switchTo = 0; yield return new WaitForSeconds(1.6f);
        gun.aimHeld = true; yield return new WaitForSeconds(0.7f);
        yield return Shot(tag + "_aim.png");
        int m0 = gun.W.mag; gun.fireHeld = true; yield return new WaitForSeconds(0.5f); gun.fireHeld = false;
        if (kind == GunFactory.RifleAk74)
        {
            // the fire selector: on fire (turned down) in the hands, and still there after the burst and the reloads below
            float sd = gun.View.SelectorDeg();
            log.WriteLine($"{tag} selector in the hands: {sd:F0} deg (fire = {GunFactory.SelectorFireDeg:F0}, safe = 0) - {(Mathf.Abs(sd - GunFactory.SelectorFireDeg) < 0.5f ? "PASS: on fire" : "FAIL")}");
        }
        log.WriteLine($"{tag}: {gun.W.name}, burst {m0} -> {gun.W.mag} rounds, rpm {gun.W.rpm}, damage {gun.W.damage}, magazine {gun.W.magSize} + {gun.W.reserve}");
        gun.aimHeld = false; yield return new WaitForSeconds(0.8f);
        IEnumerator Press() { float w0 = Time.time; while (!gun.Reloading && Time.time - w0 < 2f) { gun.reloadPressed = true; yield return null; } }
        int b = gun.W.mag; yield return Press(); float t0 = Time.time, len = gun.ReloadLen(true);
        log.WriteLine($"{tag} tactical reload started: {gun.Reloading}");
        while (Time.time - t0 < len * 0.34f) yield return null; yield return Shot(tag + "_reload_magout.png");
        while (Time.time - t0 < len * 0.49f) yield return null; yield return Shot(tag + "_reload_magin.png");
        while (Time.time - t0 < len * 1.1f) yield return null;
        log.WriteLine($"{tag} tactical reload: mag {b} -> {gun.W.mag}, reserve {gun.W.reserve}, {len:F1} s");
        gun.W.mag = 0; yield return Press(); t0 = Time.time; len = gun.ReloadLen(false);
        while (Time.time - t0 < len * ViewModel.ReloadStripAt) yield return null; yield return Shot(tag + "_reload_drop.png");
        while (Time.time - t0 < len * ViewModel.ReloadRackAt) yield return null; yield return Shot(tag + "_reload_rack.png");
        log.WriteLine($"{tag} empty reload: handle drawn {gun.View.BoltBack(0) * 1000:F0} mm at the rack");
        if (kind == GunFactory.RifleG36)
        {
            // the G36's lever swung out at the rack: close-ups of the working hand on it, from its side and from above
            log.WriteLine($"{tag} rack: {gun.View.LeverDebug()}");
            var hp = gun.View.LeverCam();
            yield return Inspect(tag + "_rack_side.png", hp + new Vector3(0.26f, 0.06f, 0.02f), hp);
            yield return Inspect(tag + "_rack_top.png", hp + new Vector3(0.05f, 0.27f, -0.04f), hp);
        }
        while (Time.time - t0 < len * 1.1f) yield return null;
        log.WriteLine($"{tag} empty reload: mag 0 -> {gun.W.mag}, reserve {gun.W.reserve}, {len:F1} s");
        if (gun.View.HasSelector) log.WriteLine($"{tag} selector after the reloads: {gun.View.SelectorDeg():F0} deg - {(Mathf.Abs(gun.View.SelectorDeg() - GunFactory.SelectorFireDeg) < 0.5f ? "PASS" : "FAIL")}");
        // the desert camouflage on it: swapped in, seen in the hands and from its side, the rifle still working, swapped out
        HeroRoster.RifleCamo = 1; gun.ApplyLoadout(); gun.switchTo = 0; yield return new WaitForSeconds(1.2f);   // (the Saiqa desert: its polymer material is still named GunCamoDesert)
        int camoR = 0, plainR = 0;
        foreach (var r in gun.View.GetComponentsInChildren<MeshRenderer>(false))
            foreach (var m in r.sharedMaterials) { if (m && m.name == "GunCamoDesert") camoR++; else if (m && m.name == "GunPolymer") plainR++; }
        log.WriteLine($"{tag} desert camo: {camoR} painted parts, {plainR} left black (the magazine) - {(camoR > 0 ? "PASS" : "FAIL")}");
        yield return Shot(tag + "_camo_ready.png");
        var cs = gun.View.HandCam(true);
        yield return Inspect(tag + "_camo_side.png", cs + new Vector3(0.55f, 0.06f, -0.12f), cs + new Vector3(0, 0, -0.2f));
        gun.aimHeld = true; yield return new WaitForSeconds(0.7f); yield return Shot(tag + "_camo_aim.png");
        int c0 = gun.W.mag; gun.fireHeld = true; yield return new WaitForSeconds(0.4f); gun.fireHeld = false; gun.aimHeld = false;
        log.WriteLine($"{tag} desert camo fires: {c0} -> {gun.W.mag} rounds - {(gun.W.mag < c0 ? "PASS" : "FAIL")}");
        HeroRoster.RifleCamo = 0; gun.ApplyLoadout(); yield return new WaitForSeconds(0.3f);
        HeroRoster.Rifle = 0; gun.ApplyLoadout(); yield return null;
        log.WriteLine($"{tag} back to the AK-47: {gun.Get(0).name}, rpm {gun.Get(0).rpm}, magazine {gun.Get(0).magSize} + {gun.Get(0).reserve}");
    }

    // every weapon in his hands, ready and aiming: each joint of each finger against the gun's real surface (none inside
    // it, none hanging off it), and close-ups of both hands from outside and from the far side
    // every weapon reloaded from empty, the old way and the new: the working hand's fingers against what it holds (the
    // magazine, the belt box, the rocket) on every frame - none inside it, none standing off it, none out straight
    IEnumerator ReloadHands(WeaponController gun)
    {
        int anatBadR = 0;
        var list = new (int slot, int mg, string name)[] { (0, -1, "ak"), (0, -2, "ak74"), (0, -3, "ak12"), (0, -4, "ak103b"), (0, -5, "ak103g"), (0, -6, "m4a1"), (0, -7, "hk416"), (0, -8, "hk417"), (0, -9, "scarh"), (0, -10, "hk437"), (0, -11, "famas"), (0, -12, "g36k"), (3, 0, "pkm"), (3, 1, "m249"), (3, 2, "hk_mg5"), (3, 3, "m240b"), (3, 4, "pkp"), (1, -1, "svd"), (4, -1, "rpg") };
        int bad = 0;
        foreach (var (slot, mg, nm) in list)
        {
            int rifle = slot == 0 && mg <= -2 ? -mg - 1 : 0;
            if (rifle > 0 && !GunFactory.RifleInstalled(rifle)) continue; if (slot == 0 && HeroRoster.Rifle != rifle) { HeroRoster.Rifle = rifle; gun.ApplyLoadout(); yield return null; }
            if (mg >= 0) { HeroRoster.MachineGun = mg; gun.ApplyLoadout(); yield return null; }
            gun.aimHeld = false; gun.switchTo = slot; yield return new WaitForSeconds(1.8f);
            int[] rm = nm == "rpg" ? new[] { 0, 3, 7 } : new[] { 0, 7 };
            for (int mi = 0; mi < rm.Length; mi++)
            {
                int mode = mi == 0 ? 0 : mi == rm.Length - 1 || nm != "rpg" ? 1 : 2; ViewModel.RocketMode = rm[mi]; ViewModel.RocketBrought = 0;
                ViewModel.ReloadFingers = mode != 0;
                gun.W.mag = 0; gun.W.reserve = Mathf.Max(gun.W.reserve, 4); float w0 = Time.time; while (!gun.Reloading && Time.time - w0 < 2f) { gun.reloadPressed = true; yield return null; }
                if (!gun.Reloading) { log.WriteLine($"reload hand on the {nm}: the reload did not start - skipped"); break; }
                int frames = 0, heldF = 0, insideF = 0, looseF = 0, stiffF = 0, insideMax = 0, looseMax = 0, stiffMax = 0, shots = 0; float deep = 0, wrist = 0, heldAt = -1; string worst = "", wristAt = ""; var badAt = new System.Text.StringBuilder(); int badN = 0; ViewModel.ReloadReach = 0; int anatF = 0; float anatWorst = 0f, anatThumb = 999f; string anatWorstAt = "";
                float t0 = Time.time, len = gun.ReloadDuration;
                while (gun.Reloading && Time.time - t0 < len + 2f)
                {
                    { gun.View.AnatomyCheck(out bool aok, out float aw, out float atm); if (!aok) { anatF++; if (aw > anatWorst || anatWorstAt.Length == 0) { anatWorst = aw; anatWorstAt = $"at {gun.View.CheckReload().u:F2}: " + gun.View.AnatomyCheck(out _, out _, out _); } } anatThumb = Mathf.Min(anatThumb, atm); }
                    var c = gun.View.CheckReload(); frames++; if (nm == "rpg" && rm[mi] == 7 && frames % 8 == 0) log.WriteLine("      " + gun.View.RocketDebug()); if (c.wrist > wrist) { wrist = c.wrist; wristAt = $"at {c.u:F2}, hold {c.kindA}>{c.kindB}"; }
                    if (c.held > 0.95f)
                    {
                        heldF++; if (heldAt < 0) heldAt = Time.time;
                        if (c.inside > 0) insideF++; if (c.loose > 0) looseF++; if (c.stiff > 0) stiffF++;
                        if (c.inside + c.loose + c.stiff > 0) { badAt.Append($" {c.u:F2}{(c.inside > 0 ? "i" : "")}{(c.loose > 0 ? "o" : "")}{(c.stiff > 0 ? "s" : "")}"); if (++badN % 8 == 1) { int cut = c.detail.IndexOf('['); badAt.Append($" ({(cut > 0 ? c.detail.Substring(0, cut) : c.detail)})"); } }
                        if (c.inside * 100 + c.loose * 10 + c.stiff > insideMax * 100 + looseMax * 10 + stiffMax || worst.Length == 0 && c.detail.Length > 0) worst = $"at {c.u:F2}: {c.detail}";
                        insideMax = Mathf.Max(insideMax, c.inside); looseMax = Mathf.Max(looseMax, c.loose); stiffMax = Mathf.Max(stiffMax, c.stiff); deep = Mathf.Max(deep, c.deep);
                        if (shots == 0 && Time.time - heldAt > len * 0.12f)
                        {
                            shots = 1; string tg = mode == 1 ? "new" : mode == 2 ? "m" + rm[mi] : "old";
                            yield return Shot($"reload_{nm}_{tg}.png");
                            var hc = gun.View.WorkHandCam();
                            yield return Inspect($"reload_{nm}_{tg}_side.png", hc + new Vector3(-0.26f, 0.03f, 0.0f), hc + new Vector3(0, 0, 0.03f));
                            yield return Inspect($"reload_{nm}_{tg}_front.png", hc + new Vector3(0.05f, -0.04f, 0.3f), hc + new Vector3(0, 0, 0.03f));
                        }
                    }
                    if (mode == 1 && shots < 2 && c.kindA == 4 && c.kindB == 4 && c.u > ViewModel.ReloadRackAt - 0.04f)
                    {
                        shots = 2; yield return Shot($"reload_{nm}_handle.png"); var hc = gun.View.WorkHandCam();
                        yield return Inspect($"reload_{nm}_handle_side.png", hc + new Vector3(0.24f, 0.06f, -0.02f), hc); yield return Inspect($"reload_{nm}_handle_rear.png", hc + new Vector3(0.05f, 0.08f, -0.24f), hc);
                    }
                    yield return null;
                }
                bool ok = insideMax == 0 && looseMax == 0 && stiffMax == 0; if (mode == 1 && !ok) bad++;
                if (mode == 1) { if (anatF > 0) anatBadR++; log.WriteLine($"   reload hand anatomy on the {nm}: {anatF} frames out of a hand's range (worst {anatWorst:F1} deg{(anatWorstAt.Length > 0 ? ", " + anatWorstAt : "")}); thumb at least {anatThumb:F1} mm from the index - {(anatF == 0 ? "PASS" : "FAIL")}"); }
                if (mode == 1) log.WriteLine($"   held on the {nm}: {gun.View.HeldDebug()}; the round brought to the hand by up to {ViewModel.RocketBrought * 100:F0} cm; the working shoulder reached in by up to {ViewModel.ReloadReach * 100:F0} cm; frames with a finger inside (i), off (o) or straight (s) at u{(badAt.Length > 0 ? badAt.ToString() : " -")}");
                log.WriteLine($"reload hand on the {nm} ({(mode == 1 ? "new" : mode == 2 ? "rocket mode " + rm[mi] : "old")}): {frames} frames, holding {heldF}; frames with a joint inside {insideF} (most {insideMax}, deepest {deep * 1000:F0} mm), with a tip off {looseF} (most {looseMax}), with a finger straight {stiffF} (most {stiffMax}); working wrist up to {wrist:F0} deg ({wristAt}){(mode == 1 ? (ok ? " - PASS" : " - FAIL") : "")}; worst {worst}");
                yield return new WaitForSeconds(0.6f);
            }
            ViewModel.ReloadFingers = true; ViewModel.RocketMode = 7;
        }
        if (HeroRoster.Rifle != 0) { HeroRoster.Rifle = 0; gun.ApplyLoadout(); }
        log.WriteLine($"reload hands on all weapons: {bad} with a finger inside, off or straight - {(bad == 0 ? "PASS" : "FAIL")}");
        log.WriteLine($"reload hand anatomy on all weapons: {anatBadR} with a joint out of a hand's range or the thumb in the index finger - {(anatBadR == 0 ? "PASS" : "FAIL")}");
    }

    // the fingers do not tremble (owner, 15 Dec 2026): on a rifle, the PKM and the SVD, aimed - held still, then fired - how far each
    // finger joint turns against its hand from one frame to the next (deg, the mean over the joints; what the solvers asked, and
    // what is shown). A hand holding still and firing should not move its fingers on the wood at all: shown, under 0.3 deg a frame
    // on average and never a step of 4 (a flick of the settling) in one frame
    IEnumerator FingerJitter(WeaponController gun)
    {
        ViewModel.JitterTraceOn = true;
        var list = new (int slot, int rifle, string name)[] { (0, 0, "ak"), (0, 5, "m4a1"), (3, 0, "pkm"), (0, 11, "g36k"), (1, -1, "svd") };      // (on the machine-gun slot the number is the machine gun)
        int bad = 0;
        foreach (var (slot, rifle, nm) in list)
        {
            if (slot == 0 && rifle > 0 && !GunFactory.RifleInstalled(rifle)) { log.WriteLine($"fingers still on the {nm}: not installed - skipped"); continue; }
            if (slot == 0 && HeroRoster.Rifle != Mathf.Max(0, rifle)) { HeroRoster.Rifle = Mathf.Max(0, rifle); gun.ApplyLoadout(); yield return null; }
            if (slot == 3 && HeroRoster.MachineGun != rifle) { HeroRoster.MachineGun = rifle; gun.ApplyLoadout(); yield return null; }
            gun.switchTo = slot; yield return new WaitForSeconds(1.4f);
            gun.aimHeld = true; yield return new WaitForSeconds(1.0f);
            var w = gun.Get(slot); if (w != null) w.mag = Mathf.Max(w.mag, 30);
            ViewModel.JitterReset(); yield return new WaitForSeconds(0.6f);
            float sr = ViewModel.JitterRaw / Mathf.Max(1, ViewModel.JitterFrames), so = ViewModel.JitterOut / Mathf.Max(1, ViewModel.JitterFrames), srM = ViewModel.JitterRawMax, soM = ViewModel.JitterOutMax; string sw = $"{ViewModel.JitterJumps} of {ViewModel.JitterFrames} frames with a jump over 10 deg, the worst {ViewModel.JitterWorst}"; string strace = ViewModel.JitterTrace.ToString();
            // (counted from 0.15 s into the burst: the trigger finger going from the frame onto the trigger as the burst starts is a move, not a tremble)
            gun.fireHeld = true; yield return new WaitForSeconds(0.15f); ViewModel.JitterReset(); yield return new WaitForSeconds(0.6f); gun.fireHeld = false;
            string ftrace = ViewModel.JitterTrace.ToString(); float fr = ViewModel.JitterRaw / Mathf.Max(1, ViewModel.JitterFrames), fo = ViewModel.JitterOut / Mathf.Max(1, ViewModel.JitterFrames), frM = ViewModel.JitterRawMax, foM = ViewModel.JitterOutMax; string fw = $"{ViewModel.JitterJumps} of {ViewModel.JitterFrames} frames with a jump over 10 deg, the worst {ViewModel.JitterWorst}";
            bool ok = so < 0.3f && fo < 0.3f && soM < 4f && foM < 4f; if (!ok) bad++;
            log.WriteLine($"fingers still on the {nm} (aimed): held still {sr:F2} deg a frame asked, {so:F2} shown (most {srM:F1} / {soM:F1}; {sw}); firing {fr:F2} asked, {fo:F2} shown (most {frM:F1} / {foM:F1}; {fw}) - {(ok ? "PASS" : "FAIL")}");
            log.WriteLine($"   joints turning over 10 deg in a frame (R/L hand, F a full settling search), held still:{strace}");
            log.WriteLine($"   ... firing:{ftrace}");
            gun.aimHeld = false; yield return new WaitForSeconds(0.5f);
        }
        if (HeroRoster.Rifle != 0) { HeroRoster.Rifle = 0; gun.ApplyLoadout(); }
        ViewModel.JitterTraceOn = false;
        log.WriteLine($"fingers still on every gun held and fired: {bad} trembling - {(bad == 0 ? "PASS" : "FAIL")}");
    }

    IEnumerator AllGrips(WeaponController gun)
    {
        int anatBad = 0;
        var list = new (int slot, int mg, string name)[] { (0, -1, "ak"), (0, -2, "ak74"), (0, -3, "ak12"), (0, -4, "ak103b"), (0, -5, "ak103g"), (0, -6, "m4a1"), (0, -7, "hk416"), (0, -8, "hk417"), (0, -9, "scarh"), (0, -10, "hk437"), (0, -11, "famas"), (0, -12, "g36k"), (3, 0, "pkm"), (3, 1, "m249"), (1, -1, "svd"), (4, -1, "rpg") };      // mg -2 .. -12: the rifles 1-11 (when installed)
        int bad = 0;
        foreach (var (slot, mg, nm) in list)
        {
            int rifle = slot == 0 && mg <= -2 ? -mg - 1 : 0;
            if (rifle > 0 && !GunFactory.RifleInstalled(rifle)) { log.WriteLine($"hands on the {nm}: not installed - skipped"); continue; } if (HeroRoster.Rifle != rifle) { HeroRoster.Rifle = rifle; gun.ApplyLoadout(); yield return null; }
            if (mg >= 0) { HeroRoster.MachineGun = mg; gun.ApplyLoadout(); yield return null; }
            gun.switchTo = slot; yield return new WaitForSeconds(1.6f);
            for (int a = 0; a < 2; a++)
            {
                gun.aimHeld = a == 1; yield return new WaitForSeconds(0.9f);
                string pose = a == 1 ? "aim" : "ready";
                var c = gun.View.CheckHands();
                bool ok = c.inside == 0 && c.loose == 0; if (!ok) bad++;
                log.WriteLine($"hands on the {nm} ({pose}): {c.joints} joints, inside {c.inside} (deepest {c.worst * 1000:F0} mm), loose {c.loose} - {(ok ? "PASS" : "FAIL")}: {c.detail}");
                {   // each joint of both hands in a hand's range and the thumb off the index finger, first person and his body
                    string af = gun.View.AnatomyCheck(out bool aok, out float aw, out float atm); var lt = player.GetComponent<HandAnatomyLate>();
                    bool r1 = true, l1 = true; string ab = lt && lt.left != null && lt.right != null ? $"right: {lt.right.Check(out r1, out _, out _)} | left: {lt.left.Check(out l1, out _, out _)}" : "-";
                    if (!aok || !r1 || !l1) anatBad++;
                    log.WriteLine($"   hand anatomy on the {nm} ({pose}) - {(aok && r1 && l1 ? "PASS" : "FAIL")}: first person {af}; his body {ab}"); log.WriteLine($"      palm on the wood: right{ViewModel.PalmWrapDebug[0]} || left{ViewModel.PalmWrapDebug[1]}");
                }
                log.WriteLine($"   {gun.View.SettleDebug()}"); log.WriteLine($"   {gun.View.ArmsDebug()}"); log.WriteLine($"   wrists on the {nm} ({pose}): {gun.View.WristDebug()}"); yield return Shot($"fpv_{nm}_{pose}.png");
                var fr = gun.View.HandCam(false); var sp = gun.View.HandCam(true);
                yield return Inspect($"hands_{nm}_{pose}_firing_out.png", fr + new Vector3(0.24f, 0.03f, 0.03f), fr);
                yield return Inspect($"hands_{nm}_{pose}_firing_in.png", fr + new Vector3(-0.2f, -0.02f, 0.07f), fr);
                yield return Inspect($"hands_{nm}_{pose}_support_under.png", sp + new Vector3(0.03f, -0.24f, 0.08f), sp);
                yield return Inspect($"hands_{nm}_{pose}_support_out.png", sp + new Vector3(-0.25f, 0.02f, 0.03f), sp);
            }
            gun.aimHeld = false;
        }
        if (HeroRoster.Rifle != 0) { HeroRoster.Rifle = 0; gun.ApplyLoadout(); }
        log.WriteLine($"hands on all weapons: {bad} poses with a finger inside or off the gun - {(bad == 0 ? "PASS" : "FAIL")}");
        log.WriteLine($"hand anatomy on all weapons, both views: {anatBad} poses with a joint out of a hand's range or the thumb in the index finger - {(anatBad == 0 ? "PASS" : "FAIL")}");
    }

    // the same, looking at the soldier's body from outside: from / at are in the player's own space (x right, y up, z ahead)
    // the takes: the camera on his left, away from the sea wall the open-ground block runs along
    IEnumerator FilmTakes()
    {
        player.aiming = false; player.sprint = false;
        // the walk (standing, not crouched)
        yield return Open(Vector2.up, 4f, 2.2f);
        player.walk = true; player.moveInput = Vector2.up; yield return new WaitForSeconds(1.0f);
        yield return Film("walk_side", 50, new Vector3(-2.4f, 0.9f, 0.6f), new Vector3(0f, 1.0f, 0.2f));
        yield return Film("walk_front", 40, new Vector3(-0.9f, 1.1f, 3.2f), new Vector3(0f, 1.1f, 0f));
        player.walk = false; player.moveInput = Vector2.zero; yield return new WaitForSeconds(0.4f);
        yield return Open(Vector2.up, 3.5f, 5f);
        player.moveInput = Vector2.up; yield return new WaitForSeconds(1.0f);
        yield return Film("run_side", 60, new Vector3(-2.6f, 0.8f, 1.0f), new Vector3(0f, 1.0f, 0.3f));
        yield return Film("run_front", 40, new Vector3(-1.0f, 0.95f, 3.4f), new Vector3(0f, 1.1f, 0f));
        player.moveInput = Vector2.zero; yield return new WaitForSeconds(0.3f);
        yield return Open(Vector2.up, 4f, 7.6f);
        player.moveInput = Vector2.up; player.sprint = true; yield return new WaitForSeconds(0.8f);
        yield return Film("sprint_side", 60, new Vector3(-2.8f, 0.75f, 1.4f), new Vector3(0f, 1.0f, 0.5f));
        yield return Film("sprint_front", 40, new Vector3(-1.2f, 0.9f, 4.0f), new Vector3(0f, 1.1f, 0f));
        player.sprint = false; player.moveInput = Vector2.zero;
    }

    // a run of frames from a camera that travels with him (offsets in his own frame), at a fixed 30 fps of game time
    IEnumerator Film(string take, int frames, Vector3 from, Vector3 at)
    {
        Time.captureFramerate = 30;
        var pt = player.transform;
        var go = new GameObject("Film camera"); var c = go.AddComponent<Camera>(); c.CopyFrom(Camera.main); c.fieldOfView = 32f; c.nearClipPlane = 0.05f; c.enabled = false;
        var rt = new RenderTexture(1280, 720, 24); var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        Vector3 smooth = pt.position;
        for (int f = 0; f < frames; f++)
        {
            yield return new WaitForEndOfFrame();
            smooth = f == 0 ? pt.position : Vector3.Lerp(smooth, pt.position, 0.5f);       // a camera car, not bolted to his hips
            var yaw = Quaternion.Euler(0, pt.eulerAngles.y, 0);
            go.transform.position = smooth + yaw * from;
            go.transform.rotation = Quaternion.LookRotation(smooth + yaw * at - go.transform.position, Vector3.up);
            c.targetTexture = rt; c.Render(); RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = null; c.targetTexture = null;
            File.WriteAllBytes(Path.Combine(outDir, $"film_{take}_{f:000}.png"), tex.EncodeToPNG());
            yield return null;
        }
        Time.captureFramerate = 0;
        Destroy(rt); Destroy(tex); Destroy(go);
    }

    IEnumerator InspectBody(string file, Vector3 from, Vector3 at)
    {
        var mt = Camera.main.transform; var pt = player.transform;
        yield return Inspect(file, mt.InverseTransformPoint(pt.TransformPoint(from)), mt.InverseTransformPoint(pt.TransformPoint(at)));
    }

    // point the camera at a world position
    void LookAt(Vector3 p)
    {
        var pivot = cam.firstPerson ? player.transform.position + Vector3.up * cam.eyeHeight : player.transform.position + Quaternion.Euler(0, cam.yaw, 0) * cam.shoulder;
        var d = p - pivot;
        cam.yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        cam.pitch = -Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg;
    }

    // the knife (also run alone with -knifeonly): the new knife in the fist, each attack, the combinations
    IEnumerator KnifeTest(WeaponController gun, Damageable near)
    {
        int before;
        // knife: contact distance only. First from two metres (must not reach), then in close: each attack
        // in turn, both grips, with a side view of the hand at the moment of contact
        var cc = player.GetComponent<CharacterController>();
        var tp = near.transform.position; var toMe = Vector3.ProjectOnPlane(player.transform.position - tp, Vector3.up).normalized;
        void StandAt(float d) { cc.enabled = false; player.transform.position = new Vector3(tp.x, player.transform.position.y, tp.z) + toMe * d; cc.enabled = true; }
        StandAt(2.0f);
        gun.switchTo = 2;
        yield return new WaitForSeconds(0.7f);
        LookAt(near.transform.position + Vector3.up * 0.55f);
        yield return null;
        yield return Shot("fp_knife.png");
        log.WriteLine("knife fist: " + ViewModel.KnifeFistDebug);
        { string ka = gun.View.AnatomyCheck(out bool kok, out _, out _); log.WriteLine($"knife hand anatomy (measured; held to range once the first-person holds are: {(kok ? "in range" : "out")}): {ka}"); }
        log.WriteLine($"first-person arms: {ViewModel.TorsoCutTris} triangles of chest and shoulders taken off the copy, {ViewModel.TorsoGearHidden} pieces of chest kit hidden");
        yield return Inspect("inspect_knife_grip.png", KnifeFrom, KnifeAt);
        before = gun.knifeHits; gun.forceKnife = ViewModel.CutAcross; gun.fireHeld = true;
        yield return new WaitForSeconds(0.8f);
        log.WriteLine($"knife from 2.0 m: {gun.knifeHits - before} hits (must be 0: a knife needs contact distance)");
        StandAt(0.9f);
        yield return new WaitForSeconds(0.3f);
        var names = new[] { "cut across", "cut down", "thrust", "stab down (reverse grip)", "rip back (reverse grip)" };
        var files = new[] { "fp_knife_slash.png", "fp_knife_cutdown.png", "fp_knife_stab.png", "fp_knife_stabdown.png", "fp_knife_rip.png" };
        int landed = 0;
        for (int kind = 0; kind < 5; kind++)
        {
            LookAt(near.transform.position + Vector3.up * 0.55f);
            before = gun.knifeHits; gun.forceKnife = kind;
            if (ViewModel.Heavy(kind)) { gun.aimHeld = true; yield return null; gun.aimHeld = false; } else gun.fireHeld = true;
            float len = ViewModel.KnifeTime(kind, 1f);
            yield return new WaitForSeconds(len * 0.3f);
            if (kind >= ViewModel.StabDown) yield return Inspect($"inspect_knife_reverse_{kind}.png", KnifeFrom + new Vector3(0, 0.1f, 0), KnifeAt + new Vector3(-0.03f, 0.12f, -0.04f));
            yield return new WaitForSeconds(len * 0.16f);
            yield return Shot(files[kind]);
            yield return new WaitForSeconds(len * 0.6f);
            int got = gun.knifeHits - before; landed += got > 0 ? 1 : 0;
            log.WriteLine($"knife {names[kind]}: {got} hits (attack played: {gun.View.LastKnife})");
            if (kind == 0) log.WriteLine($"knife slash: {got} hits");
            if (kind == 2) log.WriteLine($"knife stab: {got} hits");
            yield return new WaitForSeconds(3.3f);             // let the target stand up again
        }
        log.WriteLine($"knife: {landed} of 5 attacks landed at 0.9 m");
        // the quick combinations as the player gets them: six presses in a row, then a pause and three more
        string seq = ""; int comboHits = 0;
        for (int i = 0; i < 9; i++)
        {
            if (i == 6) yield return new WaitForSeconds(1.3f);
            LookAt(near.transform.position + Vector3.up * 0.55f);
            before = gun.knifeHits; gun.fireHeld = true;
            yield return new WaitForSeconds(0.12f);
            float tl = ViewModel.KnifeTime(gun.View.LastKnife, gun.LastKnifeSize);
            if (i == 0) { yield return new WaitForSeconds(tl * 0.3f); yield return Inspect("inspect_knife_cut.png", KnifeFrom, KnifeAt); }
            yield return new WaitForSeconds(tl + 0.02f);
            seq += $"{(gun.View.LastKnife == ViewModel.Thrust ? "thrust" : "cut")}{(gun.LastKnifeSide > 0 ? "+" : "-")}{(gun.LastKnifeSize < 0.8f ? "s" : "L")} "; comboHits += gun.knifeHits - before;
        }
        log.WriteLine($"knife combinations (+ forehand, - backhand, L large, s short): {seq}; hits {comboHits}");
    }

    // THE SUPPORT WRIST CLOSE UP (owner, 9 Dec 2026, third look): at the ready, the hand on the gun from the near side (the
    // forearm, the cuff of the glove and the back of the hand in one line or not), from under it (the palm on the wood) and
    // from the far side (the fingers' ends); then the same from the left shoulder
    IEnumerator SupportMacros(WeaponController gun, Camera camC, Damageable near, string name)
    {
        foreach (bool lft in new[] { false, true })
        {
            gun.supportShoulder = lft; gun.aimHeld = false; yield return new WaitForSeconds(lft ? 1.6f : 0.6f); LookAt(near.transform.position + Vector3.up * 0.55f); yield return new WaitForSeconds(0.3f);
            var sl = camC.transform.InverseTransformPoint(gun.View.SupportGripWorld()); float ns = lft ? 1 : -1;      // the near side: the support hand's own
            string tg = $"fp_wrist_{name}{(lft ? "_left" : "")}";
            yield return Inspect(tg + "_near.png", sl + new Vector3(0.30f * ns, 0.03f, -0.10f), sl + new Vector3(0, -0.02f, -0.05f));
            if (!lft) yield return Inspect(tg + "_under.png", sl + new Vector3(0.10f * ns, -0.30f, -0.06f), sl + new Vector3(0, 0, -0.04f));
            if (!lft) yield return Inspect(tg + "_far.png", sl + new Vector3(-0.30f * ns, 0.04f, 0.02f), sl);
            log.WriteLine($"[fpframe] wrist {name}{(lft ? " left" : "")}: {gun.View.WristDebug()}; {gun.View.TwistDebug()}; {gun.View.ArmsDebug().Split(';')[0]}");
        }
        gun.supportShoulder = false; yield return new WaitForSeconds(0.8f);
    }
    bool rackShot;
    bool quitting;          // (a branch of Shooting closed the log and asked to quit)
    IEnumerator Shooting()
    {
        var gun = player.GetComponent<WeaponController>();
        if (!gun) yield break;
        gun.externalInput = true;
        var targets = FindObjectsByType<Damageable>(FindObjectsSortMode.None);
        System.Array.Sort(targets, (a, b) => Vector3.Distance(a.transform.position, player.transform.position).CompareTo(Vector3.Distance(b.transform.position, player.transform.position)));
        log.WriteLine($"targets: {targets.Length}");
        if (targets.Length == 0) yield break;
        // rifle: aim at a near target, short burst
        var near = targets[Mathf.Min(1, targets.Length - 1)];
        log.WriteLine("target distances: " + string.Join(", ", System.Array.ConvertAll(targets, x => Vector3.Distance(x.transform.position, player.transform.position).ToString("F0"))));
        LookAt(near.transform.position + Vector3.up * 0.55f);     // torso centre (0.95 is the gap under the head)
        yield return new WaitForSeconds(0.3f);
        yield return Shot("fp_rifle_hip.png");
        log.WriteLine("right shoulder: " + gun.View.ArmsDebug());
        log.WriteLine("first-person wrists at the ready: " + gun.View.WristDebug());
        log.WriteLine("first-person pose at the ready: " + gun.View.PoseDebug());
        { var body = player.GetComponentInChildren<Animator>(); string onBody = body ? SoldierUniform.Worn(body.gameObject) : "?";
          log.WriteLine($"first-person sleeves and gloves: {ViewModel.ArmsWear}; on his body: {onBody}; uniform {SoldierUniform.PlayerKind} - {(ViewModel.ArmsWear == onBody && onBody.Length > 0 ? "PASS" : "FAIL")}"); }

        if (System.Environment.CommandLine.Contains("-fpframe"))
        {
            // the first-person framing (owner, 8 Dec 2026, beside four pictures of a modern shooter): each gun at the ready and
            // on its sights, from the right shoulder and the left, with the field of view and how tall a man 1.8 m tall
            // stands on the screen at the target's distance
            var camC = Camera.main; float dist = Vector3.Distance(near.transform.position, player.transform.position);
            bool quick = System.Environment.CommandLine.Contains("-fpq"), macro = System.Environment.CommandLine.Contains("-fpmacro"), qLeft = System.Environment.CommandLine.Contains("-fpql");      // (-fpq: the ready shots and their numbers only, for tuning; -fpmacro: with the support wrist's close looks)
            int mgWas = HeroRoster.MachineGun;
            // (the pictures and the cover figures as in a fight: a threat about all the time, so the gun is up at the ready - left
            //  calm for 2.5 s it dips a little, and the same gun measured 20 % calm and 24.5 % in the fight)
            StartCoroutine(KeepCombat(gun));
            log.WriteLine($"[fpframe] hand bones: {gun.View.HandBonesDebug()}");
            if (System.Environment.CommandLine.Contains("-fpcq"))
            {
                // (owner, 9 Dec 2026, from play: the gun huge and the support hand turned over - beside rocks, leaning with Q.
                //  Each gun, each shoulder and the Q lean, with nothing in front and with a wall 1.0 / 0.7 m off)
                var cam0 = Camera.main.transform; var wall = GameObject.CreatePrimitive(PrimitiveType.Cube); wall.name = "cq test wall";
                wall.transform.localScale = new Vector3(3f, 3f, 0.2f); wall.SetActive(false);
                int rw = HeroRoster.Rifle;
                foreach (var (name, slot, rifle) in new[] { ("ak47", 0, 0), ("pkm", 3, -1), ("svd", 1, -1), ("ak12", 0, 2) })
                {
                    if (slot >= gun.weapons.Length) continue;
                    if (rifle >= 0 && GunFactory.RifleInstalled(rifle)) { HeroRoster.Rifle = rifle; gun.ApplyLoadout(); }
                    gun.SelectSlot(slot); yield return new WaitForSeconds(0.8f);
                    foreach (int side in new[] { 0, 1, 2 })        // right, X left, Q lean
                        foreach (float dw in new[] { 0f, 1.0f, 0.7f })
                        {
                            gun.supportShoulder = side == 1; player.leanInput = side == 2 ? -1f : 0f;
                            LookAt(near.transform.position + Vector3.up * 0.55f); yield return null;
                            wall.SetActive(dw > 0);
                            if (dw > 0) { wall.transform.position = cam0.position + cam0.forward * (dw + 0.1f); wall.transform.rotation = Quaternion.LookRotation(cam0.forward); }
                            yield return new WaitForSeconds(1.4f);
                            string tag = $"fp_cq_{name}_{(side == 0 ? "r" : side == 1 ? "x" : "q")}_{(dw > 0 ? (dw * 10).ToString("F0") : "open")}";
                            yield return Shot(tag + ".png");
                            yield return new WaitForEndOfFrame(); log.WriteLine($"[fpframe] {tag}: block {gun.View.BlockNow:F2} close {gun.View.CloseNow:F2} side {gun.View.ShoulderSide:F2}; world fov {Camera.main.fieldOfView:F1} gun fov {gun.View.ViewFovNow:F1}; {gun.View.CoverDebug()}; {gun.View.FramingDebug()}; {gun.View.PoseDebug()}");
                        }
                }
                wall.SetActive(false); Object.Destroy(wall); player.leanInput = 0; gun.supportShoulder = false;
                HeroRoster.Rifle = rw; gun.ApplyLoadout(); gun.SelectSlot(0); yield return new WaitForSeconds(1.0f);
            }
            if (System.Environment.CommandLine.Contains("-fpls"))
            {
                // (owner, 9 Dec 2026: "changing the weapon on the left shoulder, the support hand shows turned over". The shoulder
                //  goes left FIRST, then each weapon is taken up in turn - caught as it comes up and once it has settled)
                gun.SelectSlot(0); gun.supportShoulder = true; yield return new WaitForSeconds(1.6f);
                int rw = HeroRoster.Rifle, mw = HeroRoster.MachineGun;
                var seq = new System.Collections.Generic.List<(string name, int slot, int rifle, int mg)> { ("ak47", 0, 0, -1), ("svd", 1, -1, -1), ("pkm", 3, -1, 0), ("m249", 3, -1, 1), ("rpg", 4, -1, -1), ("ak74", 0, 1, -1), ("ak12", 0, 2, -1), ("ak103b", 0, 3, -1), ("ak103g", 0, 4, -1), ("ak47b", 0, 0, -1) };
                foreach (var (name, slot, rifle, mg) in seq)
                {
                    if (slot >= gun.weapons.Length) continue;
                    if (rifle >= 0 && GunFactory.RifleInstalled(rifle)) { HeroRoster.Rifle = rifle; gun.ApplyLoadout(); }
                    if (mg >= 0) { HeroRoster.MachineGun = mg; gun.ApplyLoadout(); }
                    gun.SelectSlot(slot == 0 ? 1 : 0); yield return new WaitForSeconds(0.6f);      // (from another weapon, as a player changes)
                    gun.SelectSlot(slot); LookAt(near.transform.position + Vector3.up * 0.55f);
                    yield return new WaitForSeconds(0.35f); yield return Shot($"fp_ls_{name}_a.png");
                    yield return new WaitForSeconds(1.4f); yield return Shot($"fp_ls_{name}_b.png");
                    log.WriteLine($"[fpframe] left shoulder, {name} taken up: side {gun.View.ShoulderSide:F2}; {gun.View.PoseDebug()}; {gun.View.WristDebug()}; {gun.View.TwistDebug()}");
                }
                HeroRoster.Rifle = rw; HeroRoster.MachineGun = mw; gun.ApplyLoadout(); gun.supportShoulder = false; yield return new WaitForSeconds(1.0f);
                // (and the same from outside him, the V view: each shoulder, rifle and machine gun)
                gun.SetView(false); yield return new WaitForSeconds(1.0f);
                foreach (int vs in new[] { 0, 3 })
                    foreach (bool lf in new[] { false, true })
                    {
                        gun.SelectSlot(vs); gun.supportShoulder = lf; yield return new WaitForSeconds(1.6f);
                        yield return Shot($"fp_ls_tp_{vs}{(lf ? "_left" : "")}.png");
                        gun.aimHeld = true; yield return new WaitForSeconds(0.8f); yield return Shot($"fp_ls_tp_{vs}{(lf ? "_left" : "")}_ads.png"); gun.aimHeld = false;
                    }
                gun.supportShoulder = false; gun.SetView(true); yield return new WaitForSeconds(1.0f); gun.SelectSlot(0); yield return new WaitForSeconds(1.0f);
            }
            foreach (int slotM in new[] { 0, 1, 3, -3, 4 })      // -3: the machine-gun slot again with the M249 in it
            {
                int slot = slotM < 0 ? -slotM : slotM; if (slot >= gun.weapons.Length) continue;
                if (slot == 3) { HeroRoster.MachineGun = slotM < 0 ? 1 : 0; gun.ApplyLoadout(); }      // as the armory does it: the gun, its name and its numbers
                gun.SelectSlot(slot); gun.supportShoulder = false; yield return new WaitForSeconds(1.6f);
                foreach (bool left in quick && !qLeft ? new[] { false } : new[] { false, true })
                {
                    gun.supportShoulder = left; yield return new WaitForSeconds(0.8f);
                    LookAt(near.transform.position + Vector3.up * 0.55f); yield return new WaitForSeconds(0.9f);
                    string tag = $"fp_frame_{slot}{(slotM < 0 ? "m" : "")}{(left ? "_left" : "")}";
                    yield return Shot(tag + "_ready.png");
                    if (!left) log.WriteLine($"[fpframe] {tag} {gun.View.CoverEndDebug(slot == 0 ? 0 : slot == 1 ? 1 : slot == 3 ? 4 : 3)}");
                    var feet = camC.WorldToScreenPoint(near.transform.position); var head = camC.WorldToScreenPoint(near.transform.position + Vector3.up * 1.8f);
                    log.WriteLine($"[fpframe] {tag} ready: world fov {camC.fieldOfView:F1} (vertical), gun fov {gun.View.ViewFovNow:F1}, a man 1.8 m at {dist:F1} m stands {(head.y - feet.y) / Screen.height * 100f:F1} % of the screen; {gun.View.FramingDebug()}");
                    log.WriteLine($"[fpframe] {tag} ready pose: {gun.View.PoseDebug()}; {gun.View.WristDebug()}; {gun.View.ArmsDebug().Split(';')[0]}");
                    yield return new WaitForEndOfFrame(); log.WriteLine($"[fpframe] {tag} ready hold: {gun.View.CoverDebug()}; {gun.View.TwistDebug()}");
                    if (quick) continue;
                    gun.aimHeld = true; yield return new WaitForSeconds(0.7f);
                    LookAt(near.transform.position + Vector3.up * 0.55f); yield return new WaitForSeconds(0.2f);
                    yield return Shot(tag + "_ads.png");
                    if (slotM == 0 && !left && System.Environment.CommandLine.Contains("-glint"))
                    {
                        // where the bright points on the sights come from: the rubbed edges dull, then every finish of the gun dull
                        var mats = new System.Collections.Generic.List<Material>();
                        foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None)) if (r.gameObject.layer == ViewModel.GunLayer) foreach (var m in r.sharedMaterials) if (m && m.HasProperty("_Smoothness") && !mats.Contains(m)) mats.Add(m);
                        var was = new float[mats.Count]; for (int i = 0; i < mats.Count; i++) was[i] = mats[i].GetFloat("_Smoothness");
                        foreach (var m in mats) if (m.name.Contains("EdgeWear")) m.SetFloat("_Smoothness", 0f);
                        yield return Shot(tag + "_ads_noedge.png");
                        foreach (float g in new[] { 0.7f, 0.6f, 0.5f })
                        {
                            foreach (var m in mats) if (!m.name.Contains("EdgeWear")) { m.SetFloat("_Smoothness", g); if (m.HasProperty("_GlossMapScale")) m.SetFloat("_GlossMapScale", g); }
                            yield return Shot(tag + $"_ads_g{g * 100:F0}.png");
                        }
                        foreach (var m in mats) m.SetFloat("_Smoothness", 0f);
                        yield return Shot(tag + "_ads_matt.png");
                        for (int i = 0; i < mats.Count; i++) { log.WriteLine($"[glint] {mats[i].name} smoothness {was[i]:F2}"); mats[i].SetFloat("_Smoothness", was[i]); }
                    }
                    log.WriteLine($"[fpframe] {tag} aimed: world fov {camC.fieldOfView:F1}, gun fov {gun.View.ViewFovNow:F1}; {gun.View.FramingDebug()}");
                    { string fo = gun.View.FingersOverSights(out bool fclean); log.WriteLine($"[fpframe] {tag} aimed pose: {gun.View.PoseDebug()}; {gun.View.WristDebug()}; {gun.View.TriggerDebug()}; {fo} - {(fclean ? "PASS" : "FAIL")}"); log.WriteLine($"[fpframe] {tag} aimed hands: {gun.View.HandPointsDebug()}"); }
                    if (!left) { string sc = gun.View.SightCheck(slot == 0 ? 0 : slot == 1 ? 1 : slot == 3 ? 4 : 3, gun.View.ViewFovNow, camC.aspect, out bool sok); log.WriteLine($"[fpframe] {tag} sights: {sc} - {(sok ? "PASS" : "FAIL")}"); }
                    gun.fireHeld = true; yield return new WaitForSeconds(0.12f); yield return Shot(tag + "_fire.png"); gun.fireHeld = false;
                    gun.aimHeld = false; yield return new WaitForSeconds(0.5f);
                }
                gun.supportShoulder = false;
            }
            HeroRoster.MachineGun = mgWas; gun.ApplyLoadout();
            // (owner, 10 Dec 2026, a picture from the game: the bare hands with no gun before a wall) the hands with no rifle
            // in them - the knife, the grenade in hand - ahead and looking down, and the sprint
            foreach (int hs in new[] { 2, WeaponController.Nade })
            {
                gun.SelectSlot(hs); yield return new WaitForSeconds(1.4f);
                LookAt(near.transform.position + Vector3.up * 0.55f); yield return new WaitForSeconds(0.4f);
                string ht = hs == 2 ? "knife" : "nade";
                yield return Shot($"fp_hands_{ht}_ahead.png");
                LookAt(camC.transform.position + camC.transform.forward * 3f - Vector3.up * 2.2f); yield return new WaitForSeconds(0.5f);
                yield return Shot($"fp_hands_{ht}_down.png");
                log.WriteLine($"[fpframe] hands, {ht}: slot {gun.current}, visible {gun.View.visible}; {gun.View.PoseDebug()}; {gun.View.ArmsDebug().Split(';')[0]}");
            }
            gun.SelectSlot(0); yield return new WaitForSeconds(1.0f);
            // the arms' own copy of his body in the picture? every renderer on the arms' layer, and the body's own outside it
            foreach (var r in FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None))
                if (r.isVisible && r.transform.root == gun.transform.root) log.WriteLine($"[fpframe] skinned on him: {r.name} layer {r.gameObject.layer} mode {r.shadowCastingMode} on {r.enabled && r.gameObject.activeInHierarchy} mesh {(r.sharedMesh ? r.sharedMesh.name : "-")}");
            // the armory's other rifles at the ready: each one's own cover end, off its own top line
            int rifleWas = HeroRoster.Rifle;
            for (int rk = 0; rk < GunFactory.RifleCount; rk++)
            {
                if (!GunFactory.RifleInstalled(rk)) { log.WriteLine($"[fpframe] rifle {rk} not installed"); continue; }
                HeroRoster.Rifle = rk; gun.ApplyLoadout(); gun.SelectSlot(0); yield return new WaitForSeconds(1.6f);
                LookAt(near.transform.position + Vector3.up * 0.55f); yield return new WaitForSeconds(0.3f);
                yield return Shot($"fp_frame_0r{rk}_ready.png");
                log.WriteLine($"[fpframe] rifle {rk}: {gun.View.CoverEndDebug(0)}; {gun.View.FramingDebug()}"); log.WriteLine($"[fpframe] rifle {rk} profile: {gun.View.ProfileDebug(0)}");
                log.WriteLine($"[fpframe] fp_frame_0r{rk} ready pose: {gun.View.PoseDebug()}; {gun.View.WristDebug()}; {gun.View.ArmsDebug().Split(';')[0]}");
                yield return new WaitForEndOfFrame(); log.WriteLine($"[fpframe] fp_frame_0r{rk} ready hold: {gun.View.CoverDebug()}; {gun.View.TwistDebug()}");
                if (macro) yield return SupportMacros(gun, camC, near, GunFactory.RifleKey(rk));
                if (quick && qLeft)
                {
                    // (-fpql: the left shoulder's ready hold too, for tuning the mirror)
                    gun.supportShoulder = true; yield return new WaitForSeconds(1.6f); yield return Shot($"fp_frame_0r{rk}_left_ready.png");
                    log.WriteLine($"[fpframe] fp_frame_0r{rk}_left ready pose: {gun.View.PoseDebug()}; {gun.View.WristDebug()}; {gun.View.ArmsDebug().Split(';')[0]}");
                    yield return new WaitForEndOfFrame(); log.WriteLine($"[fpframe] fp_frame_0r{rk}_left ready hold: {gun.View.CoverDebug()}; {gun.View.TwistDebug()}");
                    log.WriteLine($"[fpframe] fp_frame_0r{rk}_left wrap: {ViewModel.WrapDebug} || {gun.View.SettleStepsDebug(0)}");
                    gun.supportShoulder = false; yield return new WaitForSeconds(1.0f);
                    log.WriteLine($"[fpframe] fp_frame_0r{rk} wrap: {ViewModel.WrapDebug} || {gun.View.SettleStepsDebug(1)}");
                }
                if (quick && System.Environment.CommandLine.Contains("-fpqa"))
                {
                    // (-fpqa: on the sights from both shoulders, the fingers' check only - for tuning the hold there)
                    foreach (bool lf in new[] { false, true })
                    {
                        gun.supportShoulder = lf; yield return new WaitForSeconds(lf ? 1.6f : 0.2f);
                        gun.aimHeld = true; yield return new WaitForSeconds(0.7f); yield return Shot($"fp_frame_0r{rk}{(lf ? "_left" : "")}_ads.png");
                        string fo = gun.View.FingersOverSights(out bool fclean); log.WriteLine($"[fpframe] rifle {rk}{(lf ? " left" : "")} quick aim: {fo} - {(fclean ? "PASS" : "FAIL")}");
                        gun.aimHeld = false; yield return new WaitForSeconds(0.5f);
                    }
                    gun.supportShoulder = false; yield return new WaitForSeconds(1.0f);
                }
                if (quick) continue;
                if (rk == 0)
                {
                    // the move up to the sights caught in its middle: the arc (a little lift and cant) is there only between the two ends
                    gun.aimHeld = true; for (int k = 0; k < 120 && gun.View.aimT < 0.4f; k++) yield return null;
                    float at0 = gun.View.aimT; yield return Shot("fp_frame_arc.png"); log.WriteLine($"[fpframe] arc: shot begun with the aim at {at0:F2}, ended at {gun.View.aimT:F2}");
                    gun.aimHeld = false; yield return new WaitForSeconds(0.6f);
                }
                gun.aimHeld = true; yield return new WaitForSeconds(0.7f); yield return Shot($"fp_frame_0r{rk}_ads.png");
                { string sc = gun.View.SightCheck(0, gun.View.ViewFovNow, camC.aspect, out bool sok); string fo = gun.View.FingersOverSights(out bool fclean); log.WriteLine($"[fpframe] rifle {rk} sights: gun fov {gun.View.ViewFovNow:F1}; {sc} - {(sok ? "PASS" : "FAIL")}; {fo} - {(fclean ? "PASS" : "FAIL")}; {gun.View.WristDebug()}"); log.WriteLine($"[fpframe] rifle {rk} aimed hands: {gun.View.HandPointsDebug()}"); }
                gun.aimHeld = false; yield return new WaitForSeconds(0.5f);
                gun.supportShoulder = true; yield return new WaitForSeconds(1.6f); yield return Shot($"fp_frame_0r{rk}_left_ready.png");
                log.WriteLine($"[fpframe] fp_frame_0r{rk}_left ready pose: {gun.View.PoseDebug()}; {gun.View.WristDebug()}; {gun.View.ArmsDebug().Split(';')[0]}");
                yield return new WaitForEndOfFrame(); log.WriteLine($"[fpframe] fp_frame_0r{rk}_left ready hold: {gun.View.CoverDebug()}; {gun.View.TwistDebug()}");
                // (and on the sights from the left shoulder: no finger beside the sights there either)
                gun.aimHeld = true; yield return new WaitForSeconds(0.7f); yield return Shot($"fp_frame_0r{rk}_left_ads.png");
                { string fo = gun.View.FingersOverSights(out bool fclean); log.WriteLine($"[fpframe] fp_frame_0r{rk}_left aimed pose: {gun.View.PoseDebug()}; {fo} - {(fclean ? "PASS" : "FAIL")}"); }
                gun.aimHeld = false; yield return new WaitForSeconds(0.5f);
                gun.supportShoulder = false; yield return new WaitForSeconds(1.0f);      // (each rifle from the left shoulder too)
            }
            HeroRoster.Rifle = rifleWas; gun.ApplyLoadout();
            {
                // (V5: the cost of a frame at the ready, and of the arms and gun alone)
                gun.SelectSlot(0); yield return new WaitForSeconds(1.2f);
                float sum = 0, worst = 0; int fr = 0; ViewModel.CostMs = 0;
                ViewModel.Prof.Clear(); ViewModel.Profiling = System.Environment.CommandLine.Contains("-fpprof");
                ViewModel.CostN = 0; ViewModel.CostCount = true; PlayerBodyPose.CostN = 0; PlayerBodyPose.CostCount = true;
                for (; fr < 300; fr++) { yield return null; float d = Time.unscaledDeltaTime * 1000f; sum += d; if (d > worst) worst = d; }
                ViewModel.Profiling = false; ViewModel.CostCount = false; PlayerBodyPose.CostCount = false;
                // (the median of each frame's own time, and its spread: the mean of the old meter took the machine's stalls in)
                string Med(float[] a, int n) { if (n == 0) return "-"; var b = a.Take(n).OrderBy(x => x).ToArray(); return $"{b[n / 2]:F3} ms (p10 {b[n / 10]:F3}, p90 {b[n * 9 / 10]:F3}, {n} frames)"; }
                log.WriteLine($"[fpframe] cost: {sum / fr:F1} ms a frame (worst {worst:F1}), arms and gun {ViewModel.CostMs:F2} ms");
                log.WriteLine($"[fpframe] cost median: arms and gun {Med(ViewModel.CostSamples, ViewModel.CostN)}; body pose {Med(PlayerBodyPose.CostSamples, PlayerBodyPose.CostN)}");
                foreach (var kv in ViewModel.Prof) log.WriteLine($"[fpframe] cost part: {kv.Key} {kv.Value / fr:F3} ms a frame");
            }
            if (macro)
            {
                // the support wrist close up on the guns that are not rifles: SVD, PKM, M249
                foreach (var ms in new[] { (slot: 1, mg: -1, name: "svd"), (slot: 3, mg: 0, name: "pkm"), (slot: 3, mg: 1, name: "m249") })
                {
                    if (ms.mg >= 0) { HeroRoster.MachineGun = ms.mg; gun.ApplyLoadout(); }
                    gun.SelectSlot(ms.slot); gun.supportShoulder = false; yield return new WaitForSeconds(1.6f);
                    yield return SupportMacros(gun, camC, near, ms.name);
                }
                HeroRoster.MachineGun = mgWas; gun.ApplyLoadout();
            }
            if (quick) { log.WriteLine("[fpframe] done (quick)"); log.Close(); quitting = true; Application.Quit(); yield break; }
            // THE HANDS CLOSE UP (owner, 9 Dec 2026): the firing hand and the trigger finger from the side, on the sights, with the
            // finger off the trigger (0), on its way round the guard (0.45) and on the blade (1): SVD, AK-47, G36, PKM
            foreach (var hs in new[] { (slot: 1, rifle: -1, name: "svd"), (slot: 0, rifle: 0, name: "ak47"), (slot: 0, rifle: 2, name: "ak12"), (slot: 0, rifle: 3, name: "ak103b"), (slot: 3, rifle: -1, name: "pkm") })
            {
                if (hs.rifle >= 0) { if (!GunFactory.RifleInstalled(hs.rifle)) continue; HeroRoster.Rifle = hs.rifle; gun.ApplyLoadout(); }
                if (hs.slot == 3) { HeroRoster.MachineGun = 0; gun.ApplyLoadout(); }
                gun.SelectSlot(hs.slot); gun.supportShoulder = false; yield return new WaitForSeconds(1.4f);
                LookAt(near.transform.position + Vector3.up * 0.55f); yield return new WaitForSeconds(0.8f);      // (at the ready: on the sights the SVD shows its scope's picture and no gun at all)
                foreach (float tf in new[] { 0f, 0.45f, 1f })
                {
                    ViewModel.TrigForce = tf; yield return new WaitForSeconds(0.35f);
                    var gw = gun.View.FiringGripWorld(); var mt = camC.transform; var gl = mt.InverseTransformPoint(gw);
                    yield return Inspect($"fp_hand_{hs.name}_t{tf * 100:F0}.png", gl + new Vector3(0.26f, 0.06f, 0.10f), gl + new Vector3(0, 0.0f, 0.0f));
                    yield return Inspect($"fp_hand_{hs.name}_t{tf * 100:F0}_front.png", gl + new Vector3(0.10f, -0.02f, 0.30f), gl);
                    log.WriteLine($"[fpframe] hand {hs.name} trigger {tf:F2}: {gun.View.TriggerDebug()}; {gun.View.WristDebug()}");
                }
                ViewModel.TrigForce = -1f;
                // the support hand on the sights from the far side, and from the right shoulder and the left
                foreach (bool lft in new[] { false, true })
                {
                    gun.supportShoulder = lft; gun.aimHeld = hs.slot != 1; yield return new WaitForSeconds(0.8f); LookAt(near.transform.position + Vector3.up * 0.55f); yield return new WaitForSeconds(0.2f);
                    var sw = gun.View.SupportGripWorld(); var mt2 = camC.transform; var sl = mt2.InverseTransformPoint(sw); float farS = lft ? -1 : 1;
                    yield return Inspect($"fp_hand_sup_{hs.name}{(lft ? "_left" : "")}.png", sl + new Vector3(0.30f * farS, 0.04f, 0.02f), sl);
                    log.WriteLine($"[fpframe] support hand {hs.name}{(lft ? " left" : "")}: {gun.View.WristDebug()}; {gun.View.ArmsDebug().Split(';')[0]}; {gun.View.HandPointsDebug()}");
                }
                gun.supportShoulder = false; gun.aimHeld = false; yield return new WaitForSeconds(0.4f);
            }
            HeroRoster.Rifle = rifleWas; HeroRoster.MachineGun = mgWas; gun.ApplyLoadout();
            log.WriteLine($"[fpframe] svd: {gun.View.CoverEndDebug(1)}; mg: {gun.View.CoverEndDebug(4)}");
            // what the first-person gun light costs: the mean frame on the rifle at the ready with it and without it
            {
                gun.SelectSlot(0); yield return new WaitForSeconds(1.2f); LookAt(near.transform.position + Vector3.up * 0.55f);
                int vs = QualitySettings.vSyncCount, tf = Application.targetFrameRate; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
                // (two pairs of 240 frames gave 0.26 ms one run and 0.58 the next: the first pass carried the weapon change. Now a
                //  pass thrown away, then eight pairs of short passes turn about, each pass its MEDIAN frame, and the middle of the
                //  eight differences - with the spread, so the number says how far it is to be trusted)
                const int pairs = 8, fr = 120; var d = new float[pairs]; var buf = new float[fr]; float onSum = 0, offSum = 0;
                for (int k = 0; k < 200; k++) yield return null;
                for (int pass = 0; pass < pairs * 2; pass++)
                {
                    ViewModel.GunKeyOff = pass % 2 == 1; for (int k = 0; k < 20; k++) yield return null;
                    for (int k = 0; k < fr; k++) { yield return null; buf[k] = Time.unscaledDeltaTime * 1000f; }
                    System.Array.Sort(buf); float med = buf[fr / 2];
                    if (pass % 2 == 0) { d[pass / 2] = med; onSum += med; } else { d[pass / 2] -= med; offSum += med; }
                }
                ViewModel.GunKeyOff = false; QualitySettings.vSyncCount = vs; Application.targetFrameRate = tf;
                System.Array.Sort(d); float on = onSum / pairs, off = offSum / pairs;
                log.WriteLine($"[fpframe] cost: frame {on:F2} ms with the gun light, {off:F2} ms without; the light {(d[3] + d[4]) * 0.5f:F2} ms (middle of 8 pairs, from {d[0]:F2} to {d[7]:F2})");
            }
            log.WriteLine("[fpframe] done"); log.Close(); quitting = true; Application.Quit(); yield break;      // (Quit lands at the end of the frame: Run must not go on into Combat with the log closed)
        }

        if (System.Environment.CommandLine.Contains("-griponly"))
        {
            // the choice changed on the set-up screen and put on as the mission starts (GameStart.Deploy -> DressPlayer): each uniform, on body and arms alike, and his own back on
            int was = HeroRoster.Uniform; var body = player.GetComponentInChildren<Animator>(); bool all = true; string seen = "";
            for (int k = 0; k <= SoldierUniform.Kinds; k++)
            {
                HeroRoster.Uniform = k < SoldierUniform.Kinds ? k : was; SoldierUniform.DressPlayer();
                string onBody = body ? SoldierUniform.Worn(body.gameObject) : "?"; bool ok = onBody == ViewModel.ArmsWear && onBody.Length > 0 && (k == 0 || !seen.Contains("|" + onBody + "|") || k == SoldierUniform.Kinds);
                all &= ok; seen += "|" + onBody + "|";
                if (k < SoldierUniform.Kinds) { yield return new WaitForSeconds(0.2f); yield return Shot($"fp_uniform_{k}.png"); }
            }
            log.WriteLine($"uniform changed before the mission: body and arms {seen} - {(all ? "PASS" : "FAIL")}");
        }
        yield return Inspect("inspect_grip_ready.png", GripFrom, GripAt);
        log.WriteLine("ready, " + gun.View.TriggerDebug());
        if (System.Environment.CommandLine.Contains("-jitteronly")) { yield return FingerJitter(gun); yield break; }
        if (System.Environment.CommandLine.Contains("-thumbonly"))
        {
            // (owner, 16 Dec 2026, from his eye on the sights: the firing thumb stood up behind the receiver) the AK at the ready,
            // on the sights and firing on them, from the right shoulder and the left: from the eye, and close from both sides
            foreach (bool lf in new[] { false, true })
                foreach (int st in new[] { 0, 1, 2 })
                {
                    gun.supportShoulder = lf; gun.aimHeld = st > 0; yield return new WaitForSeconds(lf && st == 0 ? 1.6f : 0.8f);
                    if (st == 2) { gun.fireHeld = true; yield return new WaitForSeconds(0.25f); }
                    string tg = $"thumb_{(lf ? "L" : "R")}_{(st == 0 ? "ready" : st == 1 ? "sights" : "firing")}";
                    yield return Shot(tg + "_eye.png");
                    string td = gun.View.ThumbDebug(out var gw); var mt = Camera.main.transform; var gl = mt.InverseTransformPoint(gw);
                    float sd = lf ? -1f : 1f;
                    yield return Inspect(tg + "_far.png", gl + new Vector3(-0.30f * sd, 0.02f, 0.02f), gl);
                    yield return Inspect(tg + "_near.png", gl + new Vector3(0.30f * sd, 0.02f, 0.02f), gl);
                    yield return Inspect(tg + "_back.png", gl + new Vector3(0.04f * sd, 0.14f, -0.22f), gl);
                    log.WriteLine($"[thumb] {tg}: {td}");
                    gun.fireHeld = false;
                }
            gun.supportShoulder = false; gun.aimHeld = false; yield break;
        }      // (the fingers' trembling alone, a few minutes)
        if (System.Environment.CommandLine.Contains("-griponly"))
        {
            log.WriteLine(gun.View.GripGeometry());
            log.WriteLine("contact: " + gun.View.GripContact());
            yield return AllGrips(gun);
            yield return ReloadHands(gun);
            yield return FingerJitter(gun);
            { var cf = new CabFist(); bool built = cf.Build(gun.View); log.WriteLine($"cab-roof fist (knocking hand): {(built ? CabFist.AnatomyLine : "not built")}; tips at {CabFist.FistClosed:F2} of the knuckles' distance from the wrist - {(built && CabFist.AnatomyOk ? "PASS" : "FAIL")}"); cf.Destroy(); }
            gun.aimHeld = false;
            if (GunFactory.RifleInstalled(1)) yield return RifleDrill(gun, 1, "ak74");
            if (GunFactory.RifleInstalled(2)) yield return RifleDrill(gun, 2, "ak12");
            if (GunFactory.RifleInstalled(3)) yield return RifleDrill(gun, 3, "ak103b");
            if (GunFactory.RifleInstalled(4)) yield return RifleDrill(gun, 4, "ak103g");
            yield break;
        }
        if (System.Environment.CommandLine.Contains("-camoonly"))
        {
            // every finish on every gun that has one, in the hands: what was painted (and that the magazine was not),
            // that the gun still fires, the frame time while the paint is made and after it; a picture from its side
            var farK = targets[targets.Length - 1];
            var guns = new System.Collections.Generic.List<(int slot, int second, int rifle, int mg, string nm)> { (3, 0, 0, 0, "pkm"), (3, 0, 0, 1, "m249"), (1, 2, 0, 0, "svd") };
            if (GunFactory.RifleInstalled(1)) guns.Add((0, 0, 1, 0, "ak74"));
            if (GunFactory.RifleInstalled(2)) guns.Add((0, 0, 2, 0, "ak12"));
            if (GunFactory.RifleInstalled(3)) guns.Add((0, 0, 3, 0, "ak103b"));
            if (GunFactory.RifleInstalled(4)) guns.Add((0, 0, 4, 0, "ak103g"));
            int bad = 0;
            foreach (var (slot, second, rk, mg, nm) in guns)
                for (int p = 0; p < GunFactory.CamoCount; p++)
                {
                    HeroRoster.SecondWeapon = second; HeroRoster.PrimaryWeapon = second == 0 ? 0 : 3; HeroRoster.Rifle = rk; HeroRoster.MachineGun = mg;
                    HeroRoster.RifleCamo = slot == 0 ? p : 0; HeroRoster.SvdCamo = slot == 1 ? p : 0; HeroRoster.MgCamo = slot == 3 ? p : 0;
                    float made0 = GunFactory.SkinMs; float worst = 0; float k0 = Time.realtimeSinceStartup;
                    gun.ApplyLoadout(); gun.switchTo = slot;
                    while (Time.realtimeSinceStartup - k0 < 1.4f) { worst = Mathf.Max(worst, Time.unscaledDeltaTime * 1000f); yield return null; }
                    if (gun.current != slot) { log.WriteLine($"camo {nm} {p}: NOT switched to it (slot {gun.current})"); bad++; continue; }
                    int frames = 0; float sum = 0; k0 = Time.realtimeSinceStartup;
                    while (Time.realtimeSinceStartup - k0 < 1f) { sum += Time.unscaledDeltaTime * 1000f; frames++; yield return null; }
                    int painted = 0, magPainted = 0, parts = 0; Transform magT = null;
                    foreach (var r in gun.View.GetComponentsInChildren<MeshRenderer>(false))
                    {
                        if (!r.enabled) continue; parts++;
                        bool sk = false; foreach (var m in r.sharedMaterials) if (GunFactory.IsSkin(m)) sk = true;
                        if (!sk) continue; painted++;
                        for (var tt = r.transform; tt; tt = tt.parent) if (tt.name == "Magazine") { magPainted++; magT = tt; break; }
                    }
                    bool ok = (p == 0 ? painted == 0 : painted > 0) && magPainted == 0;
                    LookAt(farK.transform.position + Vector3.up * 0.55f); yield return new WaitForSeconds(0.2f);
                    int c0 = gun.W.mag; gun.fireHeld = true; yield return new WaitForSeconds(0.35f); gun.fireHeld = false;
                    bool fired = gun.W.mag < c0; ok &= fired; if (!ok) bad++;
                    log.WriteLine($"camo {nm} {GunFactory.SkinName(p),-12}: painted {painted} of {parts} parts, magazine painted {magPainted}; fires {c0} -> {gun.W.mag}; " +
                                  $"paint made in {GunFactory.SkinMs - made0:F0} ms, worst frame {worst:F0} ms, then {sum / Mathf.Max(1, frames):F1} ms a frame - {(ok ? "PASS" : "FAIL")}");
                    Vector3 hr = gun.View.HandCam(false), hl = gun.View.HandCam(true), mid = (hr + hl) * 0.5f;
                    yield return Inspect($"camo_{nm}_{p}_side.png", mid + new Vector3(0.70f, 0.08f, 0.05f), mid + new Vector3(0, 0, 0.05f));
                    if (p >= 2) yield return Inspect($"camo_{nm}_{p}_close.png", hl + new Vector3(0.24f, 0.05f, 0.04f), hl);
                }
            log.WriteLine($"camo: {GunFactory.SkinTexturesMade} textures made in {GunFactory.SkinMs:F0} ms in all; failures {bad} - {(bad == 0 ? "PASS" : "FAIL")}");
            log.WriteLine("done"); log.Flush();
            Application.Quit(); yield break;
        }
        if (System.Environment.CommandLine.Contains("-kitonly"))
        {
            // the rifles' accessories (GunRifleKit): each rifle bare, with the suppressor and the laser, with the
            // suppressor and the light. What is on the gun in the hands; the "Muzzle" point at the can's front (the
            // flame and the tracer come out there); the clamp clear of the support hand; the shot quiet with the can;
            // the laser's dot on what the bore points at; the light lit and dark on its switch; the frame time.
            var farK = targets[targets.Length - 1]; int bad = 0;
            var rifles = new System.Collections.Generic.List<(int rk, string nm)> { (0, "ak47") };
            if (GunFactory.RifleInstalled(1)) rifles.Add((1, "ak74"));
            if (GunFactory.RifleInstalled(2)) rifles.Add((2, "ak12"));
            if (GunFactory.RifleInstalled(3)) rifles.Add((3, "ak103b"));
            if (GunFactory.RifleInstalled(4)) rifles.Add((4, "ak103g"));
            Transform Active(string name) { foreach (var t in gun.View.GetComponentsInChildren<Transform>(false)) if (t.name == name) return t; return null; }
            var fx = gun.GetComponent<RifleKitFx>();
            foreach (var (rk, nm) in rifles)
                foreach (var (sup, side) in new[] { (false, 0), (true, 1), (true, 2) })
                {
                    HeroRoster.SecondWeapon = 0; HeroRoster.PrimaryWeapon = 0; HeroRoster.Rifle = rk; HeroRoster.RifleOptic = side == 1 ? 2 : 0;
                    HeroRoster.RifleSuppressed = sup; HeroRoster.RifleSide = side; HeroRoster.RifleCamo = rk != 0 && side == 2 ? 2 : 0; HeroRoster.RifleCamoFull = rk != 0 && side == 2;
                    RifleKitFx.LightOn = false;
                    gun.ApplyLoadout(); gun.switchTo = 0; yield return new WaitForSeconds(1.4f);
                    if (gun.current != 0) { log.WriteLine($"kit {nm} {sup}/{side}: NOT switched to it (slot {gun.current})"); bad++; continue; }
                    var can = Active("rifle suppressor"); var laser = Active("rifle laser"); var lamp = Active("rifle light"); var clamp = Active("rifle side clamp");
                    var muzzle = Active("Muzzle"); var home = Active("Muzzle home");
                    float ahead = muzzle && home && muzzle.parent ? muzzle.parent.InverseTransformPoint(muzzle.position).z - muzzle.parent.InverseTransformPoint(home.position).z : float.NaN;
                    bool ok = (can != null) == sup && (laser != null) == (side == 1) && (lamp != null) == (side == 2) && (clamp != null) == (side > 0);
                    ok &= sup ? ahead > 0.10f && ahead < 0.20f : Mathf.Abs(ahead) < 0.002f;
                    // the clamp against the support hand: its nearest point from where the hand holds
                    var c = Camera.main; float clear = float.NaN;
                    if (clamp && c)
                    {
                        var hand = c.transform.TransformPoint(gun.View.HandCam(true)); clear = 9f;
                        foreach (var r in clamp.GetComponentsInChildren<MeshRenderer>(false)) clear = Mathf.Min(clear, Vector3.Distance(r.bounds.ClosestPoint(hand), hand));
                        ok &= clear > 0.08f;
                    }
                    // the coat on the kit: painted with the full coat, the lenses never
                    string coat = "";
                    if (side == 2 && rk != 0)
                    {
                        int kp = 0, lensP = 0;
                        foreach (var r in (clamp ? clamp : gun.View.transform).GetComponentsInChildren<MeshRenderer>(false))
                        { bool sk = false; foreach (var m in r.sharedMaterials) if (GunFactory.IsSkin(m)) sk = true; if (sk) kp++; if (sk && r.name.Contains("lens")) lensP++; }
                        if (can) foreach (var r in can.GetComponentsInChildren<MeshRenderer>(false)) foreach (var m in r.sharedMaterials) if (GunFactory.IsSkin(m)) { kp++; break; }
                        ok &= kp >= 2 && lensP == 0; coat = $"; full coat on the kit: {kp} parts painted, lenses painted {lensP}";
                    }
                    LookAt(farK.transform.position + Vector3.up * 0.55f); yield return new WaitForSeconds(0.4f);
                    // the laser's dot from the hip
                    string dot = "";
                    if (side == 1)
                    {
                        yield return new WaitForSeconds(0.2f);
                        bool shown = fx && fx.DotShown; float off = shown && c ? Vector3.Angle(c.transform.forward, fx.DotAt - c.transform.position) : float.NaN;
                        ok &= shown && off < 8f; dot = $"; laser dot {(shown ? $"on, {off:F1} deg from the middle of the view" : "NOT shown")}";
                        gun.aimHeld = true; yield return new WaitForSeconds(1.2f);
                        bool hidden = fx && !fx.DotShown; ok &= hidden; dot += hidden ? ", gone on the sights" : ", STILL there on the sights";
                        gun.aimHeld = false; yield return new WaitForSeconds(0.6f);
                    }
                    yield return Shot($"kit_{nm}_{(sup ? "can" : "bare")}_{side}_hip.png");
                    // the light: lit and dark, and the frames it costs
                    string lt = "";
                    if (side == 2)
                    {
                        // settled first (a rifle just built learns its hold and makes its paint over the first
                        // seconds), then dark, lit, dark again - 2 s each - and the paint made inside the window
                        yield return new WaitForSeconds(3f);
                        float skin0 = GunFactory.SkinMs;
                        IEnumerator Window(System.Action<float> put) { float k0 = Time.realtimeSinceStartup; int kf = Time.frameCount; yield return new WaitForSeconds(2f); put((Time.realtimeSinceStartup - k0) * 1000f / Mathf.Max(1, Time.frameCount - kf)); }
                        float dark = 0, lit = 0, dark2 = 0;
                        yield return Window(v => dark = v);
                        RifleKitFx.LightOn = true; yield return new WaitForSeconds(0.3f);
                        yield return Window(v => lit = v);
                        bool on = fx && fx.LampLit; yield return Shot($"kit_{nm}_light_on.png");
                        RifleKitFx.LightOn = false; yield return new WaitForSeconds(0.3f);
                        yield return Window(v => dark2 = v);
                        bool off = fx && !fx.LampLit; ok &= on && off;
                        lt = $"; light {(on ? "lit" : "NOT lit")} then {(off ? "dark" : "STILL lit")}; ms a frame: dark {dark:F1}, lit {lit:F1}, dark again {dark2:F1} (paint made in the window {GunFactory.SkinMs - skin0:F0} ms)";
                    }
                    Vector3 hr = gun.View.HandCam(false), hl = gun.View.HandCam(true), mid = (hr + hl) * 0.5f;
                    yield return Inspect($"kit_{nm}_{(sup ? "can" : "bare")}_{side}_side.png", mid + new Vector3(0.75f, 0.06f, 0.16f), mid + new Vector3(0, 0.02f, 0.16f));
                    if (clamp && c) { var cc = c.transform.InverseTransformPoint(clamp.position); yield return Inspect($"kit_{nm}_{side}_clamp.png", cc + new Vector3(0.30f, 0.06f, -0.04f), cc + new Vector3(0, 0, 0.03f)); }
                    // fired: quiet with the can (heard 14 m off, not 45)
                    int c0 = gun.W.mag; gun.fireHeld = true; yield return new WaitForSeconds(0.3f); gun.fireHeld = false;
                    bool fired = gun.W.mag < c0, quietOk = WeaponController.LastShotHeard == (sup ? 14f : 45f); ok &= fired && quietOk;
                    yield return new WaitForSeconds(0.5f);
                    if (!ok) bad++;
                    log.WriteLine($"kit {nm} {(sup ? "suppressed" : "bare")} side {side}: can {(can ? "on" : "off")}, laser {(laser ? "on" : "off")}, light {(lamp ? "on" : "off")}; muzzle point {ahead * 100:F1} cm ahead of its own; clamp {(float.IsNaN(clear) ? "-" : $"{clear * 100:F1} cm")} from the support hand{coat}{dot}{lt}; fires {c0} -> {gun.W.mag}, heard {WeaponController.LastShotHeard:F0} m - {(ok ? "PASS" : "FAIL")}");
                }
            HeroRoster.RifleSuppressed = false; HeroRoster.RifleSide = 0; HeroRoster.RifleOptic = 0; HeroRoster.RifleCamo = 0; HeroRoster.RifleCamoFull = false; HeroRoster.Rifle = 0;
            log.WriteLine($"kit: failures {bad} - {(bad == 0 ? "PASS" : "FAIL")}");
            log.WriteLine("done"); log.Flush();
            Application.Quit(); yield break;
        }
        if (System.Environment.CommandLine.Contains("-opticonly"))
        {
            // every rifle with every optic (GunRifleOptics): on the sights, where the eye point of the sight in use
            // falls on the screen (it must be the middle) and how far in front of the eye; that it fires; pictures
            // from the hip, on the sights and from the side. Then the full coat: the optic bodies and the steel
            // painted, the glass not. Then the machine guns' own optics, untouched.
            var farO = targets[targets.Length - 1]; int bad = 0;
            var rifles = new System.Collections.Generic.List<(int rk, string nm)> { (0, "ak47") };
            if (GunFactory.RifleInstalled(1)) rifles.Add((1, "ak74"));
            if (GunFactory.RifleInstalled(2)) rifles.Add((2, "ak12"));
            if (GunFactory.RifleInstalled(3)) rifles.Add((3, "ak103b"));
            if (GunFactory.RifleInstalled(4)) rifles.Add((4, "ak103g"));
            Transform Active(string name) { foreach (var t in gun.View.GetComponentsInChildren<Transform>(false)) if (t.name == name) return t; return null; }
            foreach (var (rk, nm) in rifles)
                for (int o = 0; o < GunFactory.RifleOpticCount; o++)
                {
                    bool full = o == 1;
                    HeroRoster.SecondWeapon = 0; HeroRoster.PrimaryWeapon = 0; HeroRoster.Rifle = rk; HeroRoster.RifleOptic = o;
                    HeroRoster.RifleCamo = full && rk != 0 ? 3 : 0; HeroRoster.RifleCamoFull = full && rk != 0;
                    gun.ApplyLoadout(); gun.switchTo = 0; yield return new WaitForSeconds(1.4f);
                    if (gun.current != 0) { log.WriteLine($"optic {nm} {o}: NOT switched to it (slot {gun.current})"); bad++; continue; }
                    var opt = Active("rifle optics"); int on = 0;
                    if (opt) for (int i = 1; i < GunFactory.RifleOpticCount; i++) { var oi = GunFactory.Find(opt, "Optic" + i); if (oi && oi.gameObject.activeInHierarchy) on = i; }
                    bool ok = on == o && (o == 0 || Active("rifle mount"));
                    LookAt(farO.transform.position + Vector3.up * 0.55f); yield return new WaitForSeconds(0.3f);
                    yield return Shot($"optic_{nm}_{o}_hip.png");
                    Vector3 hr = gun.View.HandCam(false), hl = gun.View.HandCam(true), mid = (hr + hl) * 0.5f;
                    yield return Inspect($"optic_{nm}_{o}_side.png", mid + new Vector3(0.62f, 0.10f, 0.08f), mid + new Vector3(0, 0.06f, 0.08f));
                    if (o > 0) yield return Inspect($"optic_{nm}_{o}_mount.png", mid + new Vector3(-0.34f, 0.13f, -0.06f), mid + new Vector3(0, 0.07f, -0.14f));
                    gun.aimHeld = true; yield return new WaitForSeconds(1.3f);
                    LookAt(farO.transform.position + Vector3.up * 0.55f); yield return new WaitForSeconds(0.4f);
                    var eye = o == 0 ? Active("Sight") : (opt ? GunFactory.Find(opt, "Sight" + o) : null);
                    var c = Camera.main; string where = "no eye point";
                    if (eye && c)
                    {
                        var v = c.WorldToViewportPoint(eye.position);
                        float dx = (v.x - 0.5f) * Screen.width, dy = (v.y - 0.5f) * Screen.height;
                        // in degrees off the line of sight: pixels mean little at the 4x's 7 degree field
                        float deg = Vector3.Angle(c.transform.forward, eye.position - c.transform.position);
                        where = $"eye point at ({dx:+0;-0}, {dy:+0;-0}) px from the middle ({deg:F2} deg), {v.z * 100:F1} cm ahead";
                        if (deg > 0.5f || v.z < c.nearClipPlane) ok = false;
                    }
                    else ok = false;
                    // nothing of the gun in front of the eye closer than the near plane (it would be cut open)
                    float nearest = 9f;
                    foreach (var r in gun.View.GetComponentsInChildren<MeshRenderer>(false))
                        if (r.enabled && c) { var b = r.bounds; var p0 = c.transform.InverseTransformPoint(b.ClosestPoint(c.transform.position)); if (Mathf.Abs(p0.x) < 0.02f && Mathf.Abs(p0.y) < 0.02f) nearest = Mathf.Min(nearest, p0.z); }
                    float fovAds = c ? c.fieldOfView : 0;
                    yield return Shot($"optic_{nm}_{o}_ads.png");
                    int c0 = gun.W.mag; gun.fireHeld = true; yield return new WaitForSeconds(0.35f); gun.fireHeld = false;
                    bool fired = gun.W.mag < c0; ok &= fired;
                    gun.aimHeld = false; yield return new WaitForSeconds(0.6f);
                    // the full coat: what of the optic, the mount and the rest is painted, and the glass is not
                    string coat = "";
                    if (full && rk != 0)
                    {
                        int paintedO = 0, glassPainted = 0, painted = 0, magPainted = 0, parts = 0;
                        foreach (var r in gun.View.GetComponentsInChildren<MeshRenderer>(false))
                        {
                            if (!r.enabled) continue; parts++;
                            bool sk = false, glass = false; foreach (var m in r.sharedMaterials) { if (GunFactory.IsSkin(m)) sk = true; if (m && m.name.Contains("Glass")) glass = true; }
                            if (glass && sk) glassPainted++;
                            if (!sk) continue; painted++;
                            for (var tt = r.transform; tt; tt = tt.parent) { if (tt.name == "Magazine") magPainted++; if (tt.name == "rifle optics" || tt.name == "rifle mount") { paintedO++; break; } }
                        }
                        bool cok = paintedO > 0 && glassPainted == 0 && painted > 0; ok &= cok;
                        coat = $"; full coat: painted {painted} of {parts} parts (optic and mount {paintedO}, magazine {magPainted}), glass painted {glassPainted}";
                        yield return Inspect($"optic_{nm}_full_side.png", mid + new Vector3(0.70f, 0.08f, 0.05f), mid + new Vector3(0, 0.03f, 0.05f));
                    }
                    if (!ok) bad++;
                    log.WriteLine($"optic {nm} {o}: on {on}; {where}; nearest part in the line of sight {nearest * 100:F1} cm; field of view on the sights {fovAds:F1}; fires {c0} -> {gun.W.mag}{coat} - {(ok ? "PASS" : "FAIL")}");
                }
            // the machine guns: their optics as before
            HeroRoster.Rifle = 0; HeroRoster.RifleOptic = 0; HeroRoster.RifleCamo = 0; HeroRoster.RifleCamoFull = false;
            foreach (var (mg, po) in new[] { (0, 1), (1, 3) })
            {
                HeroRoster.MachineGun = mg; HeroRoster.PkmOptic = po; gun.ApplyLoadout(); gun.switchTo = 3; yield return new WaitForSeconds(1.4f);
                var oi = Active("Optic" + po); gun.aimHeld = true; yield return new WaitForSeconds(1.3f);
                LookAt(farO.transform.position + Vector3.up * 0.55f); yield return new WaitForSeconds(0.3f);
                yield return Shot($"optic_mg{mg}_{po}_ads.png");
                bool ok = gun.current == 3 && (oi || po == 3);
                if (!ok) bad++;
                log.WriteLine($"optic machine gun {mg} optic {po}: slot {gun.current}, optic shown {(oi ? "yes" : "no")}, field of view {Camera.main.fieldOfView:F1} - {(ok ? "PASS" : "FAIL")}");
                gun.aimHeld = false; yield return new WaitForSeconds(0.5f);
            }
            log.WriteLine($"optics: failures {bad} - {(bad == 0 ? "PASS" : "FAIL")}");
            log.WriteLine("done"); log.Flush();
            Application.Quit(); yield break;
        }
        if (System.Environment.CommandLine.Contains("-cantonly"))
        {
            // the cant of each long gun as the eye sees it: standing at the ready, crouched at the ready, crouched on
            // the sights; looking down at the ground in front, as in the owner's picture; the hands on it
            var farC = targets[targets.Length - 1];
            // (the controller's slots: 0 rifle, 1 SVD, 3 machine gun - 4 is the RPG; the machine gun is the PKM or the M249)
            foreach (var (wi, mg, nm) in new[] { (0, -1, "ak"), (1, -1, "svd"), (3, 0, "pkm"), (3, 1, "m249") })
            {
                if (mg >= 0) { HeroRoster.MachineGun = mg; gun.ApplyLoadout(); yield return null; }
                gun.switchTo = wi; yield return new WaitForSeconds(1.4f);
                if (gun.current != wi) { log.WriteLine($"cant {nm}: NOT switched to it (still on slot {gun.current})"); continue; }
                LookAt(farC.transform.position + Vector3.up * 0.55f); cam.pitch = 48f;
                player.crouch = false; yield return new WaitForSeconds(3.6f);           // calm: the low ready settles
                float stand = gun.View.CantDeg(); yield return Shot($"cant_{nm}_stand.png");
                player.crouch = true; yield return new WaitForSeconds(1.2f);
                float crouch = gun.View.CantDeg(); yield return Shot($"cant_{nm}_crouch.png");
                string arms = gun.View.ArmsDebug(), trig = gun.View.TriggerDebug();
                Vector3 hl = gun.View.HandCam(true);
                yield return Inspect($"cant_{nm}_support.png", hl + new Vector3(-0.30f, 0.04f, 0.04f), hl + new Vector3(0, 0.03f, 0));
                LookAt(farC.transform.position + Vector3.up * 0.55f);
                gun.aimHeld = true; yield return new WaitForSeconds(1.2f);
                float ads = gun.View.CantDeg(); yield return Shot($"cant_{nm}_ads.png");
                gun.aimHeld = false; player.crouch = false; yield return new WaitForSeconds(0.8f);
                log.WriteLine($"cant {nm}: standing {stand:+0.0;-0.0} deg, crouched {crouch:+0.0;-0.0} deg, on the sights {ads:+0.0;-0.0} deg (+ = top in, to the left); crouched hands: {arms.Substring(0, Mathf.Min(arms.Length, 160))}; {trig}");
            }
            log.WriteLine("done"); log.Flush();
            Application.Quit(); yield break;
        }
        if (System.Environment.CommandLine.Contains("-svdonly"))
        {
            // the SVD alone: the rifle side on in the hands, the firing hand on the grip from the right, then the
            // PSO-1 by day and at night (its lamp lights the reticle red)
            var farS = targets[targets.Length - 1];
            gun.switchTo = 1; yield return new WaitForSeconds(1.2f);
            LookAt(farS.transform.position + Vector3.up * 0.55f); yield return new WaitForSeconds(0.3f);
            yield return Shot("svd_hip.png");
            log.WriteLine("svd: " + gun.View.TriggerDebug());
            Vector3 hr = gun.View.HandCam(false), hl = gun.View.HandCam(true), mid = (hr + hl) * 0.5f;
            yield return Inspect("svd_side_right.png", mid + new Vector3(0.75f, 0.05f, 0f), mid);
            yield return Inspect("svd_grip_right.png", hr + new Vector3(0.28f, 0.03f, 0.02f), hr);
            yield return Inspect("svd_support_left.png", hl + new Vector3(-0.30f, 0.04f, 0.04f), hl + new Vector3(0, 0.03f, 0));
            yield return Inspect("svd_support_under.png", hl + new Vector3(0.05f, -0.28f, -0.04f), hl + new Vector3(0, 0.03f, 0));
            yield return Inspect("svd_support_right.png", hl + new Vector3(0.30f, 0.06f, 0.06f), hl + new Vector3(0, 0.03f, 0));
            gun.aimHeld = true; yield return new WaitForSeconds(1.0f);
            LookAt(farS.transform.position + Vector3.up * 0.6f); yield return new WaitForSeconds(1.5f);
            log.WriteLine($"svd scoped: field of view {Camera.main.fieldOfView:F2} deg, aiming {gun.Aiming}, screen {Screen.width}x{Screen.height}, target {Vector3.Distance(farS.transform.position, player.transform.position):F0} m");
            yield return Shot("svd_scope_day.png");
            TimeOfDay.Set(4, true); yield return new WaitForSeconds(1.0f);
            yield return Shot("svd_scope_night.png");
            TimeOfDay.Set(2, true); gun.aimHeld = false; yield return new WaitForSeconds(0.6f);
            log.WriteLine("done"); log.Flush();
            Application.Quit(); yield break;
        }
        if (System.Environment.CommandLine.Contains("-knifeonly")) { yield return Inspect("inspect_trigger_finger.png", new Vector3(-0.05f, -0.02f, 0.5f), new Vector3(0.08f, -0.18f, 0.32f)); yield return KnifeTest(gun, near); yield break; }
        log.WriteLine("ready, " + gun.View.ShoulderDebug());
        yield return Inspect("inspect_shoulder.png", new Vector3(0.5f, 0.12f, -0.25f), new Vector3(0.06f, -0.2f, 0.12f));
        log.WriteLine(gun.View.HandleDebug());
        gun.aimHeld = true;
        yield return new WaitForSeconds(0.6f);
        LookAt(near.transform.position + Vector3.up * 0.55f);
        yield return null;
        yield return Shot("fp_rifle_ads.png");
        yield return Inspect("inspect_grip_trigger.png", new Vector3(0.36f, -0.1f, 0.2f), new Vector3(0.0f, -0.135f, 0.24f));
        log.WriteLine("aiming, " + gun.View.TriggerDebug());
        int before = gun.hits;
        gun.fireHeld = true;
        yield return new WaitForSeconds(0.25f);
        yield return Shot("fp_rifle_fire.png");
        yield return new WaitForSeconds(0.35f);
        gun.fireHeld = false; gun.aimHeld = false;
        // straight after the burst the rifle is back at the ready with the finger still on the trigger: the side
        // view shows which part of the finger is on it
        yield return new WaitForSeconds(0.22f);
        yield return Inspect("inspect_finger_on_trigger.png", GripFrom, GripAt);
        log.WriteLine("after the burst, " + gun.View.TriggerDebug());
        log.WriteLine($"rifle burst at {Vector3.Distance(near.transform.position, player.transform.position):F0} m: {gun.hits - before} hits, mag {gun.W.mag}");
        yield return new WaitForSeconds(0.4f);
        // reload: the magazine comes out and a new one goes in
        // tactical reload (rounds left): fresh mag strips the old one, old one kept, one stays chambered
        int before2 = gun.W.mag;
        gun.reloadPressed = true;
        float t0 = Time.time, tlen = gun.ReloadLen(true);
        IEnumerator UntilT(float u) { while (Time.time - t0 < tlen * u) yield return null; }
        yield return UntilT(0.13f);
        yield return Shot("fp_reload_pouch.png");
        yield return UntilT(0.34f);
        yield return Shot("fp_reload_magout.png");              // the fresh magazine beside the one in the rifle, both in the hand
        yield return Inspect("inspect_tac_two_mags.png", new Vector3(-0.5f, -0.05f, 0.3f), new Vector3(0f, -0.14f, 0.3f));
        log.WriteLine("reload debug: " + gun.View.ReloadDebug());
        yield return UntilT(0.49f);
        yield return Shot("fp_reload_magin.png");
        yield return UntilT(1.1f);
        log.WriteLine($"tactical reload: tactical {gun.LastReloadTactical}, mag {before2} -> {gun.W.mag}, reserve {gun.W.reserve}");
        // emergency reload (empty): old mag drops, fresh one in, charging handle racked
        gun.W.mag = 0; gun.reloadPressed = true;
        float r0 = Time.time, rlen = gun.ReloadLen(false);
        IEnumerator Until(float u) { while (Time.time - r0 < rlen * u) yield return null; }
        yield return Until(0.22f);
        yield return Shot("fp_reload_draw.png");                // the fresh mag coming up from the chest rig
        yield return Inspect("inspect_reload_up.png", new Vector3(-0.75f, 0.02f, 0.2f), new Vector3(0f, -0.08f, 0.3f));
        yield return Until(ViewModel.ReloadStripAt);
        yield return Shot("fp_reload_drop.png");                // the fresh mag knocks the empty one out
        yield return Until(ViewModel.ReloadUnderAt);
        yield return Shot("fp_reload_under.png");               // hand passing under the rifle
        yield return Until(ViewModel.ReloadRackAt - 0.05f);
        yield return Shot("fp_reload_handle.png");              // hand on the charging handle, from underneath
        yield return Inspect("inspect_rack.png", new Vector3(0.5f, -0.02f, 0.34f), new Vector3(0.07f, -0.13f, 0.4f));
        yield return Until(ViewModel.ReloadRackAt);
        yield return Shot("fp_reload_rack.png");                // handle to the rear
        yield return Until(1.12f);
        log.WriteLine($"emergency reload: tactical {gun.LastReloadTactical}, mag 0 -> {gun.W.mag}, dropped mags on the ground {GameObject.FindObjectsByType<Transform>(FindObjectsSortMode.None).Length > 0 && GameObject.Find("Dropped mag") != null}");
        // leaning out right, then left
        player.leanInput = 1f; yield return new WaitForSeconds(0.5f);
        yield return Shot("fp_lean_right.png");
        var camT = Camera.main.transform; log.WriteLine($"lean right: head {Vector3.Dot(camT.position - player.transform.position, player.transform.right):F2} m to the side, roll {camT.eulerAngles.z:F0} deg");
        player.leanInput = -1f; yield return new WaitForSeconds(0.6f);
        yield return Shot("fp_lean_left.png");
        log.WriteLine($"lean left: shoulder side {gun.View.ShoulderSide:F2} (-1 = rifle in the left shoulder)");
        player.leanInput = 0; yield return new WaitForSeconds(0.5f);
        log.WriteLine($"lean released: shoulder side {gun.View.ShoulderSide:F2}");
        // support-side shoulder held with X: ready, aimed, a burst and a reload from that side
        gun.supportShoulder = true; yield return new WaitForSeconds(0.16f);
        yield return Shot("fp_shoulder_switch.png");            // half way across
        yield return new WaitForSeconds(0.45f);
        yield return Shot("fp_left_ready.png");
        log.WriteLine("left shoulder: " + gun.View.ArmsDebug());
        gun.aimHeld = true; yield return new WaitForSeconds(0.5f);
        LookAt(near.transform.position + Vector3.up * 0.55f); yield return null;
        yield return Shot("fp_left_ads.png");
        int hitsL = gun.hits; gun.fireHeld = true; yield return new WaitForSeconds(0.3f); gun.fireHeld = false; gun.aimHeld = false;
        log.WriteLine($"left shoulder burst at {Vector3.Distance(near.transform.position, player.transform.position):F0} m: {gun.hits - hitsL} hits, shoulder side {gun.View.ShoulderSide:F2}");
        yield return new WaitForSeconds(0.5f);
        gun.reloadPressed = true; yield return new WaitForSeconds(gun.ReloadLen(true) * 0.36f);
        yield return Shot("fp_left_reload.png");
        yield return new WaitForSeconds(gun.ReloadLen(true) * 0.75f);
        // and with the magazine empty: from the left shoulder the right hand changes the magazine and then
        // racks the handle itself, straight away - the rifle must not be ready before the bolt has been drawn
        gun.W.mag = 0; gun.reloadPressed = true;
        bool upShot = false; float l0 = Time.time, llen = gun.ReloadLen(false), drawn = 0; int roundsAtRack = -1;
        while (Time.time - l0 < llen * 1.1f)
        {
            float u = (Time.time - l0) / llen, bb = gun.View.BoltBack(0);
            if (bb > drawn) { drawn = bb; roundsAtRack = gun.W.mag; }
            if (u > 0.3f && !upShot) { upShot = true; yield return Shot("fp_left_reload_up.png"); }
            if (u > ViewModel.ReloadRackAt - 0.03f && u < ViewModel.ReloadRackAt && !rackShot) { rackShot = true; yield return Shot("fp_left_rack.png"); yield return Inspect("inspect_left_rack.png", new Vector3(0.5f, -0.02f, 0.34f), new Vector3(-0.07f, -0.13f, 0.4f)); }
            yield return null;
        }
        log.WriteLine($"left shoulder, empty reload: charging handle drawn {drawn * 1000:F0} mm by the working (right) hand, magazine read {roundsAtRack} at that moment, {gun.W.mag} after; shoulder side {gun.View.ShoulderSide:F2}");
        gun.supportShoulder = false; yield return new WaitForSeconds(0.6f);
        // kneeling and prone
        player.crouch = true; yield return new WaitForSeconds(0.7f);
        yield return Shot("fp_kneel.png");
        player.crouch = false; player.prone = true; yield return new WaitForSeconds(1.2f);
        LookAt(near.transform.position + Vector3.up * 0.55f); yield return null;
        yield return Shot("fp_prone.png");
        gun.aimHeld = true; yield return new WaitForSeconds(0.5f);
        LookAt(near.transform.position + Vector3.up * 0.55f); yield return null;
        yield return Shot("fp_prone_ads.png");
        int hitsP = gun.hits; gun.fireHeld = true; yield return new WaitForSeconds(0.3f); gun.fireHeld = false; gun.aimHeld = false;
        log.WriteLine($"prone burst: {gun.hits - hitsP} hits, eye {Camera.main.transform.position.y - player.transform.position.y:F2} m above the ground");
        player.prone = false; yield return new WaitForSeconds(1.0f);
        // sprint across open ground: rifle up in the firing hand, the other hand off it
        var keepPos = player.transform.position; cam.yaw = startYaw + 180f; cam.pitch = 4f;
        player.moveInput = Vector2.up; player.sprint = true;
        yield return new WaitForSeconds(1.3f);
        yield return Shot("fp_sprint_carry.png");
        yield return Inspect("inspect_sprint_carry.png", new Vector3(0.55f, 0.05f, 0.5f), new Vector3(0.04f, -0.12f, 0.2f));
        log.WriteLine($"sprint carry: speed {player.Speed:F1} m/s, sprinting {player.Sprinting}");
        player.moveInput = Vector2.zero; player.sprint = false;
        yield return new WaitForSeconds(0.5f);
        var ccS = player.GetComponent<CharacterController>(); ccS.enabled = false; player.transform.position = keepPos; ccS.enabled = true;
        LookAt(near.transform.position + Vector3.up * 0.55f);
        yield return new WaitForSeconds(0.4f);
        // low ready after a quiet moment
        yield return new WaitForSeconds(3.2f);
        yield return Shot("fp_low_ready.png");
        // sniper (the SVD): farthest target, scope in (the PSO-1 reticle), one shot - it loads itself
        var far = targets[targets.Length - 1];
        gun.switchTo = 1;
        yield return new WaitForSeconds(0.6f);
        LookAt(far.transform.position + Vector3.up * 0.55f);
        yield return null;
        yield return Shot("fp_sniper_hip.png");
        { var (vs, ve) = gun.View.SupportArmViewport(); log.WriteLine($"svd at the hip: support shoulder at ({vs.x:F2}, {vs.y:F2}), elbow at ({ve.x:F2}, {ve.y:F2}) in the view; down {ViewModel.SupportDrop * 100:F0} cm"); }
        log.WriteLine($"svd at the hip: support shoulder forward {ViewModel.SupportReachFwd * 100:F0} cm (at most 15), arm stretched x{ViewModel.SupportStretch:F2} (1.00 = not at all; at most 1.25)");
        gun.aimHeld = true;
        yield return new WaitForSeconds(0.9f);
        LookAt(far.transform.position + Vector3.up * 0.6f);
        yield return null;
        yield return Shot("fp_scope.png");
        before = gun.hits;
        gun.fireHeld = true; yield return null; yield return null;
        gun.aimHeld = false;
        yield return new WaitForSeconds(0.55f);
        yield return Shot("fp_sniper_after.png");
        log.WriteLine($"sniper at {Vector3.Distance(far.transform.position, player.transform.position):F0} m: {gun.hits - before} hits");
        gun.fireHeld = false;
        yield return new WaitForSeconds(0.8f);
        yield return KnifeTest(gun, near);
        gun.switchTo = 0;
        yield return new WaitForSeconds(0.6f);
        log.Flush();
    }

    // a parked car that is not burnt out: rounds into a door must leave holes on the bodywork, rounds into
    // a window must break the glass
    IEnumerator Cars()
    {
        var gun = player.GetComponent<WeaponController>(); var cc = player.GetComponent<CharacterController>();
        Transform holder = null; foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None)) if (t.name == "Cars" && t.childCount > 0) { holder = t; break; }
        if (!holder || !gun) { log.WriteLine("cars: none in the scene"); yield break; }
        Collider best = null; Vector3 stand = Vector3.zero; float bd = 1e9f;
        foreach (Transform car in holder)
        {
            if (car.name.Contains("burnt")) continue;
            var body = car.Find("Body collider"); var col = body ? body.GetComponent<Collider>() : null; if (!col) continue;
            foreach (float side in new[] { 1f, -1f })
            {
                var from = col.bounds.center + car.right * side * 5.5f;
                if (!Physics.Raycast(from + Vector3.up * 20, Vector3.down, out var g, 30f) || g.point.y < -0.1f || g.point.y > 0.6f) continue;
                if (Physics.Linecast(g.point + Vector3.up * 1.5f, col.bounds.center, out var blk) && blk.collider != col) continue;      // something in the way
                float d = Vector3.Distance(g.point, player.transform.position);
                if (d < bd) { bd = d; best = col; stand = g.point; }
            }
        }
        if (!best) { log.WriteLine($"cars: {holder.childCount} cars, none with a body collider and a clear side to stand at"); yield break; }
        cc.enabled = false; player.transform.position = stand + Vector3.up * 0.1f; cc.enabled = true;
        player.moveInput = Vector2.zero; gun.switchTo = 0; gun.Get(0).mag = gun.Get(0).magSize;       // a full magazine for the two bursts
        var b = best.bounds; Vector3 door = new(b.center.x, b.min.y + b.size.y * 0.42f, b.center.z), pane = new(b.center.x, b.min.y + b.size.y * 0.8f, b.center.z);
        yield return new WaitForSeconds(0.6f);
        gun.aimHeld = true; LookAt(door); yield return new WaitForSeconds(0.6f); LookAt(door); yield return null;
        int h0 = CarDamage.BodyHoles, g0 = CarDamage.GlassHits;
        gun.fireHeld = true; yield return new WaitForSeconds(0.32f); gun.fireHeld = false; gun.aimHeld = false;
        yield return new WaitForSeconds(0.5f);
        yield return Shot("car_holes.png");
        log.WriteLine($"car body ({best.transform.parent.name}): {CarDamage.BodyHoles - h0} holes, {CarDamage.GlassHits - g0} glass hits from rounds aimed at the door");
        gun.aimHeld = true; LookAt(pane); yield return new WaitForSeconds(0.6f); LookAt(pane); yield return null;
        h0 = CarDamage.BodyHoles; g0 = CarDamage.GlassHits;
        gun.fireHeld = true; yield return new WaitForSeconds(0.12f);
        yield return Shot("car_glass_breaking.png");
        yield return new WaitForSeconds(0.2f); gun.fireHeld = false; gun.aimHeld = false;
        yield return new WaitForSeconds(0.6f);
        yield return Shot("car_glass.png");
        log.WriteLine($"car glass: {CarDamage.GlassHits - g0} hits on glass, {CarDamage.PanesBroken} pane(s) broken out, {CarDamage.BodyHoles - h0} holes from rounds aimed at the window");
        // a tyre: the car must drop on that corner
        var bt = best.transform; var lb = ((MeshCollider)best).sharedMesh.bounds; var pl = bt.InverseTransformPoint(player.transform.position);
        float sx = pl.x > lb.center.x ? 1 : -1;
        var wheel = bt.TransformPoint(new Vector3(lb.center.x + sx * lb.size.x * 0.47f, lb.min.y + lb.size.y * 0.17f, lb.center.z + lb.size.z * 0.5f * 0.62f));
        var carRoot = bt.parent; var rot0 = carRoot.rotation; int t0 = CarDamage.TyresBurst;
        gun.aimHeld = true; LookAt(wheel); yield return new WaitForSeconds(0.6f); LookAt(wheel); yield return null;
        gun.fireHeld = true; yield return new WaitForSeconds(0.3f); gun.fireHeld = false; gun.aimHeld = false;
        yield return new WaitForSeconds(0.9f);
        yield return Shot("car_tyre.png");
        log.WriteLine($"car tyre: {CarDamage.TyresBurst - t0} tyre(s) burst, the car tilted {Quaternion.Angle(rot0, carRoot.rotation):F1} degrees");
        // and from close up
        var closer = stand + Vector3.ProjectOnPlane(b.center - stand, Vector3.up).normalized * 3.1f;
        cc.enabled = false; player.transform.position = closer + Vector3.up * 0.1f; cc.enabled = true;
        yield return new WaitForSeconds(0.4f);
        LookAt(Vector3.Lerp(door, pane, 0.55f)); yield return new WaitForSeconds(0.5f);
        yield return Shot("car_damage_close.png");
        // an enemy on the far side of the car fires at the player through it: his rounds must mark it too
        var spawner = FindFirstObjectByType<EnemySpawner>(); var hp = player.GetComponent<PlayerHealth>();
        if (spawner && hp)
        {
            hp.invulnerable = true;
            foreach (var o in EnemyAI.All.ToArray()) if (o) Destroy(o.gameObject);
            yield return null;
            var far = b.center + Vector3.ProjectOnPlane(b.center - stand, Vector3.up).normalized * 7f;
            if (Physics.Raycast(far + Vector3.up * 20, Vector3.down, out var fg, 30f)) far = fg.point;
            cc.enabled = false; player.transform.position = stand + Vector3.up * 0.1f; cc.enabled = true;
            player.crouch = true;                              // down behind the car, so his rounds meet the car first
            var foe = Instantiate(spawner.enemyPrefab, far + Vector3.up * 0.05f, Quaternion.LookRotation(Vector3.ProjectOnPlane(stand - far, Vector3.up))).GetComponent<EnemyAI>();
            yield return null;
            foe.Alert(player.transform.position);
            int eh = CarDamage.BodyHoles, eg = CarDamage.GlassHits, ep = CarDamage.PanesBroken, es = EnemyAI.ShotsFired;
            yield return new WaitForSeconds(7f);
            log.WriteLine($"enemy fire on the car: {EnemyAI.ShotsFired - es} rounds fired, {CarDamage.BodyHoles - eh} holes in the body, {CarDamage.GlassHits - eg} hits on glass, {CarDamage.PanesBroken - ep} pane(s) broken out");
            player.crouch = false; if (foe) Destroy(foe.gameObject);
            cc.enabled = false; player.transform.position = closer + Vector3.up * 0.1f; cc.enabled = true;
            yield return new WaitForSeconds(0.4f);
            LookAt(Vector3.Lerp(door, pane, 0.55f)); yield return new WaitForSeconds(0.5f);
            yield return Shot("car_after_enemy_fire.png");
        }
        log.Flush();
    }

    // a window of a building: found by looking round for a point the glass mask calls glass, then shot
    IEnumerator BuildingGlass()
    {
        var gun = player.GetComponent<WeaponController>(); if (!gun) yield break;
        var eye = player.transform.position + Vector3.up * 1.62f; bool found = false; Vector3 at = Vector3.zero; int probes = 0, walls = 0; string why = "";
        for (float pitch = 2; pitch <= 26 && !found; pitch += 3)
            for (float yaw = 0; yaw < 360 && !found; yaw += 4)
            {
                var d = Quaternion.Euler(-pitch, yaw, 0) * Vector3.forward;
                if (!Physics.Raycast(eye, d, out var h, 70f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || h.distance < 8f) continue;
                probes++;
                if (CarDamage.BuildingGlassAt(h)) { found = true; at = h.point; }
                else { if (CarDamage.LastBuildingProbe == "wall") walls++; else if (CarDamage.LastBuildingProbe != "not a facade" && CarDamage.LastBuildingProbe != "not a mesh collider" && CarDamage.LastBuildingProbe != "no renderer") why = CarDamage.LastBuildingProbe; }
            }
        if (!found) { log.WriteLine($"building glass: none found in {probes} looks ({walls} facade walls){(why != "" ? ", " + why : "")}"); yield break; }
        gun.switchTo = 0; gun.Get(0).mag = gun.Get(0).magSize;
        int g0 = CarDamage.BuildingGlassHits, p0 = CarDamage.PanesBroken;
        gun.aimHeld = true; LookAt(at); yield return new WaitForSeconds(0.7f); LookAt(at); yield return null;
        gun.fireHeld = true; yield return new WaitForSeconds(0.14f);
        yield return Shot("building_glass_breaking.png");
        yield return new WaitForSeconds(0.45f); gun.fireHeld = false;
        yield return new WaitForSeconds(0.7f);
        yield return Shot("building_glass.png");
        gun.aimHeld = false;
        log.WriteLine($"building glass at {Vector3.Distance(eye, at):F0} m: {CarDamage.BuildingGlassHits - g0} hits on window glass, {CarDamage.PanesBroken - p0} pane(s) broken out");
        log.Flush();
    }

    // being hit, badly hurt, and dying: what the player sees
    IEnumerator Wounds()
    {
        var hp = player.GetComponent<PlayerHealth>(); if (!hp) yield break;
        hp.invulnerable = false; int h0 = HitFeedback.PlayerHits;
        var from = player.transform.position + player.transform.forward * 10f + player.transform.right * 6f;
        hp.Damage(22f, from); yield return new WaitForSeconds(0.25f);
        yield return Shot("hurt_hit.png");
        hp.Damage(22f, from); yield return new WaitForSeconds(0.2f); hp.Damage(26f, from);
        yield return new WaitForSeconds(0.9f);
        yield return Shot("hurt_low_health.png");
        log.WriteLine($"player hit: {HitFeedback.PlayerHits - h0} hits felt, health {hp.Health:F0}");
        hp.Damage(200f, from);
        yield return new WaitForSeconds(0.7f);
        yield return Shot("death_falling.png");
        var gunD = player.GetComponent<WeaponController>();
        yield return new WaitForSeconds(0.25f);
        yield return Shot("death_support_hand_gone.png");            // about 1 s in: the support hand has dropped, the rifle sags in one hand
        log.WriteLine($"player death, {gunD.View.DeadT:F1} s in: support hand off, firing hand still on");
        yield return new WaitForSeconds(0.75f);
        yield return Shot("death_rifle_released.png");               // about 1.7 s in: the firing hand has let go
        log.WriteLine($"player death: dead {hp.Dead}, view {HitFeedback.DeathView:F2} of the way down, eye {Camera.main.transform.position.y - player.transform.position.y:F2} m above the ground, roll {Camera.main.transform.eulerAngles.z:F0} deg");
        yield return new WaitForSeconds(1.6f);
        yield return Shot("death_fade.png");
        yield return new WaitForSeconds(2.6f);
        // he lies until the shahada has been said over him (HitFeedback / PlayerHealth.respawnAt), then he is back
        { float tw = 0; while (hp.Dead && tw < 16f) { tw += Time.deltaTime; yield return null; } yield return new WaitForSeconds(0.6f); }
        log.WriteLine($"player respawned: dead {hp.Dead}, health {hp.Health:F0}, view back up {HitFeedback.DeathView:F2}; the shahada played {HitFeedback.ShahadaPlayed}");
        hp.invulnerable = true;
        log.Flush();
    }

    // walk-up views of the landmarks, taken in the real game for presenting the prototype
    IEnumerator Showcase()
    {
        var palace = GameObject.Find("palace");
        if (!palace) yield break;
        var b = new Bounds(palace.transform.position, Vector3.zero);
        foreach (var r in palace.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
        var cc = player.GetComponent<CharacterController>();
        void Teleport(Vector3 p) { cc.enabled = false; player.transform.position = p; cc.enabled = true; }
        var front = palace.transform.forward; var side = palace.transform.right;
        Teleport(new Vector3(b.center.x, 0.2f, b.center.z) + front * 24f + side * 10f);
        player.moveInput = Vector2.zero;
        yield return new WaitForSeconds(0.3f);
        LookAt(b.center + Vector3.up * 1.5f - side * 4f);
        yield return new WaitForSeconds(0.6f);
        yield return Shot("showcase_palace.png");
        Teleport(new Vector3(b.center.x, 0.2f, b.center.z) + front * 6.5f - side * 14f);
        yield return new WaitForSeconds(0.3f);
        LookAt(b.center + front * 6.5f + side * 6f + Vector3.up * 1.4f);
        yield return new WaitForSeconds(0.6f);
        yield return Shot("showcase_arcade.png");
        // the roundabout and the lighthouse from the Corniche side
        var rb = GameObject.Find("roundabout");
        if (rb)
        {
            Teleport(rb.transform.position + (rb.transform.position - b.center).normalized * -6f + Vector3.Cross(Vector3.up, (rb.transform.position - b.center).normalized) * 26f + Vector3.up * 0.2f);
            yield return new WaitForSeconds(0.3f);
            LookAt(rb.transform.position + Vector3.up * 3f);
            yield return new WaitForSeconds(0.6f);
            yield return Shot("showcase_roundabout.png");
        }
        // cars: fine, shot up, burnt out - seen from the middle of the road
        foreach (var s in new[] { 0, 1, 2, 10, 11, 12 })
        {
            var mk = GameObject.Find("CarMarker" + s); if (!mk) continue;
            var look = mk.transform.position; var from = look - mk.transform.forward * 6.5f + Vector3.Cross(Vector3.up, mk.transform.forward) * 3f;
            if (!Physics.Raycast(from + Vector3.up * 30, Vector3.down, out var g, 40) || g.point.y < -0.1f || g.point.y > 0.6f) continue;   // stand on the street
            Teleport(g.point + Vector3.up * 0.1f);
            yield return new WaitForSeconds(0.3f);
            LookAt(look + Vector3.up * 0.6f);
            yield return new WaitForSeconds(0.5f);
            yield return Shot($"showcase_car{s}.png");
        }
        // the lighthouse at its real spot, seen from the street
        var lh = FindLighthouseInScene();
        if (lh != Vector3.zero)
        {
            var away = Vector3.ProjectOnPlane(player.transform.position - lh, Vector3.up).normalized;
            for (int tries = 0; tries < 8; tries++)
            {
                var spot = lh + Quaternion.Euler(0, tries * 45f, 0) * away * 32f;
                if (Physics.Raycast(spot + Vector3.up * 60, Vector3.down, out var hit, 80f) && hit.point.y < 1f && hit.point.y > -0.1f
                    && (!Physics.Linecast(hit.point + Vector3.up * 1.6f, lh + Vector3.up * 12f, out var block) || Vector2.Distance(new Vector2(block.point.x, block.point.z), new Vector2(lh.x, lh.z)) < 9f))
                { Teleport(hit.point + Vector3.up * 0.1f); break; }
            }
            yield return new WaitForSeconds(0.3f);
            LookAt(lh + Vector3.up * 9f);
            yield return new WaitForSeconds(0.6f);
            yield return Shot("showcase_lighthouse.png");
            log.WriteLine($"lighthouse at {lh}, viewed from {player.transform.position}");
        }
        // the Tripo landmark ruins, each from the street in front of it
        int li = 0;
        foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
        {
            if (!t.name.StartsWith("Landmark ")) continue;
            var rs = t.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) continue;
            var lb = rs[0].bounds; foreach (var r in rs) lb.Encapsulate(r.bounds);
            var fwd = t.forward;
            foreach (float back in new[] { 16f, 11f, 7f })
            {
                var spot = lb.center + fwd * (lb.extents.magnitude * 0.35f + back);
                if (Physics.Raycast(spot + Vector3.up * 60, Vector3.down, out var hit, 80f) && hit.point.y < 1f && hit.point.y > -0.1f) { Teleport(hit.point + Vector3.up * 0.1f); break; }
            }
            yield return new WaitForSeconds(0.3f);
            LookAt(lb.center + Vector3.up * lb.extents.y * 0.1f);
            yield return new WaitForSeconds(0.6f);
            yield return Shot($"landmark_{li++}_{t.name.Replace(' ', '_')}.png");
            log.WriteLine($"{t.name}: {lb.size.x:F0} x {lb.size.y:F0} x {lb.size.z:F0} m, viewed from {player.transform.position}");
        }
    }

    static Vector3 FindLighthouseInScene()
    {
        var marker = GameObject.Find("LighthouseMarker");
        if (marker) return marker.transform.position;
        foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
            if (t.name.ToLower().Contains("lighthouse") && t.GetComponentInChildren<Renderer>())
            {
                var b = new Bounds(t.position, Vector3.zero);
                foreach (var r in t.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
                if (b.size.y > 10) return new Vector3(b.center.x, 0, b.center.z);
            }
        return Vector3.zero;
    }

    // an enemy 14 m in front: he should turn and fire; a rifle burst should drop him and count a kill
    IEnumerator Combat()
    {
        var gun = player.GetComponent<WeaponController>(); var hp = player.GetComponent<PlayerHealth>();
        var spawner = FindFirstObjectByType<EnemySpawner>();
        if (!gun || !hp || !spawner) { log.WriteLine("combat: no spawner / health"); yield break; }
        log.WriteLine($"enemies: {EnemyAI.All.Count} alive at start, {spawner.spots.Length} spawn spots");
        // open ground in front of the player
        Vector3 at = Vector3.zero; bool ok = false;
        for (int k = 0; k < 12 && !ok; k++)
        {
            var dir = Quaternion.Euler(0, k * 30f, 0) * player.transform.forward; var p = player.transform.position + dir * 14f;
            if (Physics.Raycast(p + Vector3.up * 20, Vector3.down, out var g, 30f) && g.point.y > -0.05f && g.point.y < 0.5f
                && !Physics.Linecast(player.transform.position + Vector3.up * 1.6f, g.point + Vector3.up * 1.3f)) { at = g.point; ok = true; }
        }
        if (!ok) { log.WriteLine("combat: no open spot"); yield break; }
        var e = Instantiate(spawner.enemyPrefab, at + Vector3.up * 0.05f, Quaternion.LookRotation(Vector3.ProjectOnPlane(player.transform.position - at, Vector3.up))).GetComponent<EnemyAI>();
        hp.invulnerable = false; float before = hp.Health;
        gun.externalInput = true; gun.switchTo = 0;
        yield return new WaitForSeconds(0.4f);
        LookAt(e.transform.position + Vector3.up * 1.2f);
        yield return new WaitForSeconds(2.2f);
        yield return Shot("enemy_firing.png");
        log.WriteLine($"enemy mode {e.Mode}, crouched {e.Crouched}, cover moves {e.CoverMoves}, path left {e.PathLeft:F1}");
        log.WriteLine($"enemy sees player {e.SeesPlayer}; player health {before:F0} -> {hp.Health:F0} after 2.6 s under fire");
        hp.invulnerable = true;
        int kills = hp.Kills;
        LookAt(e.transform.position + Vector3.up * 1.2f);
        gun.aimHeld = true; yield return new WaitForSeconds(0.35f);
        for (int i = 0; i < 10 && !e.IsDead; i++) { LookAt(e.transform.position + Vector3.up * (e.Crouched ? 0.9f : 1.2f)); gun.fireHeld = true; yield return new WaitForSeconds(0.25f); }
        gun.fireHeld = false; gun.aimHeld = false;
        log.WriteLine($"enemy after the burst: mode {e.Mode}, crouched {e.Crouched}, cover moves {e.CoverMoves}, dead {e.IsDead}");
        if (!e.IsDead) e.Hit(500, e.transform.position + Vector3.up, player.transform.forward);   // he got behind cover: finish him to test the kill record
        yield return new WaitForSeconds(1.0f);
        yield return Shot("enemy_down.png");
        log.WriteLine($"enemy dead {e.IsDead}; kills {kills} -> {hp.Kills}, best {hp.Best}");
        log.WriteLine($"enemy hit feedback: {HitFeedback.EnemyGrunts} grunts, {HitFeedback.BloodMarks} blood marks so far");
        // his rifle is on the ground now: walk over and take what was left in it
        yield return new WaitForSeconds(1.2f);
        var drops = WeaponPickups.Drops; var keep = player.transform.position;
        if (drops.Count > 0 && drops[0].gun)
        {
            var d0 = drops[0]; var cc0 = player.GetComponent<CharacterController>();
            var gp = d0.gun.position; var back = Vector3.ProjectOnPlane(keep - gp, Vector3.up).normalized;
            cc0.enabled = false; player.transform.position = new Vector3(gp.x, keep.y, gp.z) + back * 1.5f + Vector3.up * 0.05f; cc0.enabled = true;
            yield return new WaitForSeconds(0.4f);
            LookAt(d0.gun.position);
            yield return new WaitForSeconds(0.4f);
            yield return Shot("pickup_prompt.png");
            int before0 = gun.Get(0).reserve; int got = WeaponPickups.TakeNearest();
            int sniperBefore = gun.Get(1).reserve;
            log.WriteLine($"pickup: rifle on the ground {d0.gun.position.y:F2} m up, {d0.spareMags} mags + {d0.magRounds} rounds of {d0.calibre} in it; took {got}, reserve {before0} -> {gun.Get(0).reserve}, rifles left {drops.Count}");
            log.WriteLine($"pickup ammunition: {d0.calibre} went to weapon {WeaponPickups.LastWeapon} ({gun.Get(Mathf.Max(0, WeaponPickups.LastWeapon)).name}); sniper reserve unchanged {gun.Get(1).reserve == sniperBefore}; a 5.45x39 rifle would feed weapon {WeaponPickups.WeaponFor("5.45x39")} (-1 = none)");
            yield return new WaitForSeconds(0.3f);
            yield return Shot("pickup_taken.png");
            cc0.enabled = false; player.transform.position = keep; cc0.enabled = true;
            yield return new WaitForSeconds(0.3f);
        }
        else log.WriteLine($"pickup: no rifle dropped ({drops.Count})");
        log.Flush();
    }

    // an enemy out of sight, 35-70 m away by road: told where the player is, he must find a way round the
    // buildings, then take cover and fight from it
    IEnumerator EnemyMovement()
    {
        var hp = player.GetComponent<PlayerHealth>(); var spawner = FindFirstObjectByType<EnemySpawner>();
        if (!hp || !spawner) yield break;
        hp.invulnerable = true;
        foreach (var o in EnemyAI.All.ToArray()) if (o) Destroy(o.gameObject);                 // a clean street for the test
        yield return null;
        var eye = player.transform.position + Vector3.up * 1.6f;
        var tri = UnityEngine.AI.NavMesh.CalculateTriangulation();
        bool pOn = UnityEngine.AI.NavMesh.SamplePosition(player.transform.position, out var pn, 2f, UnityEngine.AI.NavMesh.AllAreas);
        log.WriteLine($"movement: navmesh {tri.indices.Length / 3} triangles at runtime; player on it {pOn} ({(pOn ? Vector3.Distance(pn.position, player.transform.position) : -1):F1} m)");
        int nRange = 0, nHidden = 0, nPath = 0, nRound = 0;
        EnemyAI e = null; float straight = 0, path = 0;
        foreach (var s in spawner.spots)
        {
            straight = Vector3.Distance(s, player.transform.position);
            if (straight < 30f || straight > 90f) continue; nRange++;
            if (!Physics.Linecast(eye, s + Vector3.up * 1.4f) || !Physics.Linecast(eye + Vector3.up * 3f, s + Vector3.up * 4f)) continue; nHidden++;   // hidden by a building, not a palm
            var np = new UnityEngine.AI.NavMeshPath();
            if (!UnityEngine.AI.NavMesh.CalculatePath(s, pOn ? pn.position : player.transform.position, UnityEngine.AI.NavMesh.AllAreas, np) || np.status != UnityEngine.AI.NavMeshPathStatus.PathComplete) continue; nPath++;
            path = 0; for (int i = 1; i < np.corners.Length; i++) path += Vector3.Distance(np.corners[i - 1], np.corners[i]);
            nRound++;                                                       // want a way round, not a straight line
            e = Instantiate(spawner.enemyPrefab, s, Quaternion.identity).GetComponent<EnemyAI>(); break;
        }
        log.WriteLine($"  spots in range {nRange}, hidden {nHidden}, with a full path {nPath}, path goes round {nRound}");
        if (!e) { log.WriteLine("movement: no hidden spot with a path round"); yield break; }
        yield return null;
        e.Alert(player.transform.position);
        log.WriteLine($"movement: enemy {straight:F0} m away in a straight line, {path:F0} m by road");
        float t0 = Time.time; var start = e.transform.position; bool saw = false;
        while (Time.time - t0 < 25f && !e.IsDead)
        {
            if (e.SeesPlayer && !saw) { saw = true; log.WriteLine($"  sees the player after {Time.time - t0:F1} s, {Vector3.Distance(e.transform.position, player.transform.position):F0} m away (walked {Vector3.Distance(start, e.transform.position):F0} m)"); }
            if (saw && e.Mode == EnemyAI.State.Cover && e.Crouched) break;
            yield return null;
        }
        log.WriteLine($"  after {Time.time - t0:F1} s: mode {e.Mode}, crouched {e.Crouched}, cover moves {e.CoverMoves}, {Vector3.Distance(e.transform.position, player.transform.position):F0} m from the player");
        LookAt(e.transform.position + Vector3.up * 1.0f);
        yield return new WaitForSeconds(0.4f);
        yield return Shot("enemy_cover.png");
        // watch him peek and duck for a few seconds
        int peeks = 0; bool wasCrouched = e.Crouched; float t1 = Time.time;
        while (Time.time - t1 < 8f && !e.IsDead) { if (wasCrouched && !e.Crouched) peeks++; wasCrouched = e.Crouched; yield return null; }
        log.WriteLine($"  in 8 s: popped up {peeks} times, mode {e.Mode}, cover moves {e.CoverMoves}; all enemies so far fired {EnemyAI.ShotsFired} rounds, threw {EnemyAI.GrenadesThrown} grenades");
        Destroy(e.gameObject);
        log.Flush();
    }

    // three alerted enemies 14-24 m away: screenshots every 1.5 s of how they run, take cover, peek and shoot
    IEnumerator EnemyWatch()
    {
        var hp = player.GetComponent<PlayerHealth>(); var spawner = FindFirstObjectByType<EnemySpawner>();
        if (!hp || !spawner) yield break;
        hp.invulnerable = true;
        foreach (var o in EnemyAI.All.ToArray()) if (o) Destroy(o.gameObject);
        yield return null;
        var list = new System.Collections.Generic.List<EnemyAI>();
        var eye = player.transform.position + Vector3.up * 1.6f;
        for (int k = 0; k < 24 && list.Count < 3; k++)
        {
            var dir = Quaternion.Euler(0, k * 15f, 0) * player.transform.forward; var p = player.transform.position + dir * (14f + (k % 3) * 5f);
            if (!UnityEngine.AI.NavMesh.SamplePosition(p, out var nh, 2f, UnityEngine.AI.NavMesh.AllAreas) || nh.position.y < -0.2f || nh.position.y > 0.6f) continue;
            if (Physics.Linecast(eye, nh.position + Vector3.up * 1.3f)) continue;
            bool near = false; foreach (var o in list) if (Vector3.Distance(o.transform.position, nh.position) < 5f) near = true; if (near) continue;
            var e = Instantiate(spawner.enemyPrefab, nh.position, Quaternion.LookRotation(Vector3.ProjectOnPlane(player.transform.position - nh.position, Vector3.up))).GetComponent<EnemyAI>();
            list.Add(e);
        }
        yield return null;
        foreach (var e in list) e.Alert(player.transform.position);
        log.WriteLine($"watch: {list.Count} enemies 14-24 m away");
        for (int i = 0; i < 6; i++)
        {
            yield return new WaitForSeconds(1.5f);
            EnemyAI look = null; float best = 1e9f;
            foreach (var e in list) if (e && !e.IsDead) { float d = Vector3.Distance(e.transform.position, player.transform.position); if (d < best) { best = d; look = e; } }
            if (look) LookAt(look.transform.position + Vector3.up * 1.0f);
            yield return null;
            yield return Shot($"watch_{i}.png");
            log.WriteLine($"  {i * 1.5f + 1.5f:F1} s: " + string.Join("; ", list.ConvertAll(e => e ? $"{e.Mode} crouched {e.Crouched} sees {e.SeesPlayer} {Vector3.Distance(e.transform.position, player.transform.position):F0} m" : "gone")));
        }
        log.WriteLine($"  rounds fired {EnemyAI.ShotsFired}, grenades {EnemyAI.GrenadesThrown}");
        foreach (var e in list) if (e) Destroy(e.gameObject);
        log.Flush();
    }

    // into the sea on his own feet: wade until the water is at his chest, then swim - rifle on his back,
    // head above water, no drowning - out to sea, back, and out onto the sand again
    // the map edge: walk into the smoke band and stay - the warning, no harm at all, and a gentle push back out
    IEnumerator Boundary()
    {
        var mb = FindFirstObjectByType<MapBoundary>(); var hp = player.GetComponent<PlayerHealth>(); var cc = player.GetComponent<CharacterController>();
        if (!mb || !hp || !cc) { log.WriteLine("boundary: none in the scene"); yield break; }
        var keep = player.transform.position;
        // the land-side edge nearest the start, a few metres into the danger band, on the ground
        Vector3 best = Vector3.zero; bool ok = false;
        foreach (var side in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
        {
            var p = startPos + side * 1000f; p.x = Mathf.Clamp(p.x, -mb.half, mb.half); p.z = Mathf.Clamp(p.z, -mb.half, mb.half);
            p -= side * (mb.inset - 8f);                 // 8 m into the band: past where the gentle push starts
            if (Physics.Raycast(new Vector3(p.x, 60, p.z), Vector3.down, out var g, 120f) && g.point.y > -0.1f) { best = g.point; ok = true; break; }
        }
        if (!ok) { log.WriteLine("boundary: no dry ground at the edge"); yield break; }
        cc.enabled = false; player.transform.position = best + Vector3.up * 0.1f; cc.enabled = true;
        hp.invulnerable = false; float h0 = hp.Health;
        float d0 = mb.PlayerDepth;
        LookAt(best + (best - startPos).normalized * 20f + Vector3.up * 2f);
        yield return new WaitForSeconds(1.5f);
        yield return Shot("boundary_warning.png");
        float h1 = hp.Health;
        yield return new WaitForSeconds(4.5f);
        yield return Shot("boundary_later.png");
        float d1 = mb.PlayerDepth;
        log.WriteLine($"boundary: in the smoke at {best}; health {h0:F0} -> {h1:F0} -> {hp.Health:F0} after 6 s (dead {hp.Dead}); depth in the band {d0:F1} -> {d1:F1} m - harmless {(hp.Health >= h0 && !hp.Dead ? "PASS" : "FAIL")}");
        hp.invulnerable = true;
        cc.enabled = false; player.transform.position = keep; cc.enabled = true;
        yield return new WaitForSeconds(2f);
    }

    // STRICT RULE 1: the player is never left unable to move. (a) a solid object appears right on top of him - as
    // when a wreck or a dumpster ends up overlapping his body: he must walk out of it. (b) he walks into a wall and
    // keeps pushing: he must stay on his side of it, and must not be "freed" through it.
    IEnumerator NeverStuck()
    {
        var cc = player.GetComponent<CharacterController>(); if (!cc) yield break;
        cc.enabled = false; player.transform.position = startPos; cc.enabled = true;
        cam.yaw = player.yaw = startYaw; player.moveInput = Vector2.zero;
        yield return new WaitForSeconds(0.4f);
        var fwd = Quaternion.Euler(0, startYaw, 0) * Vector3.forward;
        int ok = 0, cases = 0;
        foreach (var (name, size, off) in new[] { ("a 1.2 m block right on him", new Vector3(1.2f, 2f, 1.2f), 0f), ("a 1.6 m dumpster he is half inside", new Vector3(1.6f, 1.4f, 1.6f), 0.7f), ("a 3 m wreck on top of him", new Vector3(3f, 1.6f, 2f), 0.3f) })
        {
            cc.enabled = false; player.transform.position = startPos; cc.enabled = true;
            yield return new WaitForSeconds(0.2f);
            var at = player.transform.position;
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube); box.name = "Stuck test";
            box.transform.SetPositionAndRotation(at + fwd * off + Vector3.up * size.y * 0.5f, Quaternion.Euler(0, startYaw + 20f, 0)); box.transform.localScale = size;
            Physics.SyncTransforms();
            int f0 = PlayerController.Freed; float best = 0, t = 0;
            // he tries each way in turn, as a player would: forward, back, left, right
            foreach (var dir in new[] { Vector2.up, Vector2.down, Vector2.left, Vector2.right })
            {
                player.moveInput = dir; t = 0;
                while (t < 0.9f) { t += Time.deltaTime; yield return null; }
                best = Mathf.Max(best, Vector3.Distance(player.transform.position, at));
            }
            player.moveInput = Vector2.zero;
            bool free = best > 0.8f; cases++; if (free) ok++;
            log.WriteLine($"never stuck: {name}: moved {best:F2} m in 3.6 s, stood free {PlayerController.Freed - f0} time(s) - {(free ? "PASS" : "FAIL")}");
            Destroy(box); yield return null;
        }
        // (b) the wall
        cc.enabled = false; player.transform.position = startPos; cc.enabled = true;
        yield return new WaitForSeconds(0.2f);
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube); wall.name = "Stuck test wall";
        wall.transform.SetPositionAndRotation(startPos + fwd * 2.5f + Vector3.up * 1.5f, Quaternion.Euler(0, startYaw, 0)); wall.transform.localScale = new Vector3(8f, 3f, 0.5f);
        Physics.SyncTransforms();
        int f1 = PlayerController.Freed; float tw = 0; player.moveInput = Vector2.up;
        while (tw < 2.5f) { tw += Time.deltaTime; yield return null; }
        float along = Vector3.Dot(player.transform.position - startPos, fwd);
        player.moveInput = Vector2.down; tw = 0;
        while (tw < 1f) { tw += Time.deltaTime; yield return null; }
        float backTo = Vector3.Dot(player.transform.position - startPos, fwd);
        player.moveInput = Vector2.zero;
        bool held = along < 2.25f && along > 1.2f && PlayerController.Freed == f1 && backTo < along - 0.8f; cases++; if (held) ok++;
        log.WriteLine($"never stuck: pushing on a wall 2.25 m ahead for 2.5 s: stopped at {along:F2} m, moved by the watch {PlayerController.Freed - f1} time(s), walked back to {backTo:F2} m - {(held ? "PASS" : "FAIL")}");
        Destroy(wall);
        log.WriteLine($"never stuck: {ok} of {cases} passed (pushes slowed down {PlayerController.PushesLimited})");
        cc.enabled = false; player.transform.position = startPos; cc.enabled = true;
        yield return new WaitForSeconds(0.3f);
    }

    // The PKM in its three versions: held ready, aimed, fired in a burst; the box changed (cover up, belt laid, cover
    // shut, handle drawn); then lying behind it on the bipod; then seen from outside.
    IEnumerator Pkm(string tag = "pkm")
    {
        var gun = player.GetComponent<WeaponController>(); var cc = player.GetComponent<CharacterController>(); if (!gun || !cc) yield break;
        gun.externalInput = true; gun.SetView(true);
        cc.enabled = false; player.transform.position = startPos; cc.enabled = true;
        cam.yaw = player.yaw = startYaw; cam.pitch = 0f; player.moveInput = Vector2.zero;
        gun.switchTo = 3; yield return new WaitForSeconds(1.3f);
        var w = gun.Get(3); string[] nm = { "iron", "holo", "dot", "4x" };
        for (int o = 0; o < (HeroRoster.MachineGun == 1 ? 4 : 3); o++)
        {
            HeroRoster.PkmOptic = o; cam.pitch = 0f; yield return new WaitForSeconds(0.6f);
            yield return Shot($"{tag}_{nm[o]}_ready.png");
            if (o == 0) { var (vs, ve) = gun.View.SupportArmViewport(); log.WriteLine($"{tag} ready: support shoulder at ({vs.x:F2}, {vs.y:F2}), elbow at ({ve.x:F2}, {ve.y:F2}) in the view - elbow {(ve.y < 0 || ve.x < 0 || ve.z < 0 ? "off the screen" : "ON THE SCREEN")}; shoulder forward {ViewModel.SupportReachFwd * 100:F0} cm, down {ViewModel.SupportDrop * 100:F0} cm, arm stretched x{ViewModel.SupportStretch:F2}; shoulder {(vs.y < 0 || vs.x < 0 || vs.z < 0 ? "off the screen" : "ON THE SCREEN")}"); }
            yield return Inspect($"{tag}_{nm[o]}_side.png", new Vector3(0.75f, 0.12f, 0.35f), new Vector3(0.0f, -0.1f, 0.4f));
            gun.aimHeld = true; yield return new WaitForSeconds(0.8f);
            yield return Shot($"{tag}_{nm[o]}_aim.png");
            int m0 = w.mag; float p0 = cam.pitch; ViewModel.BeltSteps = 0; ViewModel.BeltMaxShift = 0; SpentCase.ResetStats(); gun.fireHeld = true;
            yield return new WaitForSeconds(0.3f);
            yield return Shot($"{tag}_{nm[o]}_fire.png");
            yield return new WaitForSeconds(0.25f);
            gun.fireHeld = false; float climb = p0 - cam.pitch;
            yield return new WaitForSeconds(0.5f);
            log.WriteLine($"{tag} {nm[o]}: aimed burst of {m0 - w.mag} rounds in 0.6 s, muzzle climbed {Mathf.Abs(climb):F2} deg, field of view {Camera.main.fieldOfView:F0} deg, sight shown {gun.View.PkmOptic}; the belt drawn in {ViewModel.BeltSteps} times, up to {ViewModel.BeltMaxShift * 1000:F1} mm - {(ViewModel.BeltSteps >= (m0 - w.mag) - 1 && ViewModel.BeltMaxShift > 0.008f ? "PASS" : "FAIL")}; {CaseLine(m0 - w.mag, GunFactory.MgCalibre(HeroRoster.MachineGun), GunFactory.MgThrowsLinks(HeroRoster.MachineGun))}");
            gun.aimHeld = false; yield return new WaitForSeconds(0.4f);
        }
        // a long burst from the shoulder against the same from the bipod
        HeroRoster.PkmOptic = 1; yield return new WaitForSeconds(0.3f);
        float Climb0 = 0;
        for (int pass = 0; pass < 2; pass++)
        {
            player.prone = pass == 1; player.crouch = false; cam.pitch = 0f;
            yield return new WaitForSeconds(1.2f);
            gun.aimHeld = true; yield return new WaitForSeconds(0.8f);
            if (pass == 0) log.WriteLine($"{tag} standing: support shoulder forward {ViewModel.SupportReachFwd * 100:F0} cm, arm stretched x{ViewModel.SupportStretch:F2}");
            if (pass == 1) { yield return Shot(tag + "_prone_bipod_aim.png"); gun.aimHeld = false; yield return new WaitForSeconds(0.5f); yield return Shot(tag + "_prone_bipod.png"); gun.aimHeld = true; yield return new WaitForSeconds(0.6f); }
            int m0 = w.mag; float p0 = cam.pitch, y0 = cam.yaw; gun.fireHeld = true;
            yield return new WaitForSeconds(1.5f);
            gun.fireHeld = false; float climb = Mathf.Abs(p0 - cam.pitch) + Mathf.Abs(Mathf.DeltaAngle(y0, cam.yaw));
            if (pass == 0) Climb0 = climb;
            log.WriteLine($"{tag} {(pass == 0 ? "standing" : "prone on the bipod")}: {m0 - w.mag} rounds in 1.5 s, the sights moved {climb:F2} deg" + (pass == 1 ? $" - {(climb < Climb0 * 0.6f ? "PASS" : "FAIL")} (steadier than standing)" : ""));
            gun.aimHeld = false; yield return new WaitForSeconds(0.5f);
        }
        player.prone = false; cam.pitch = 0f; yield return new WaitForSeconds(1.2f);
        // the box changed
        int mBefore = w.mag; gun.reloadPressed = true; yield return null; yield return null;
        float t0 = Time.time, len = gun.ReloadLen(false);
        IEnumerator Until(float u) { while (Time.time - t0 < len * u) yield return null; }
        yield return Until(ViewModel.PkmCoverOpenAt); yield return Shot(tag + "_reload_1_cover_open.png");
        yield return Inspect(tag + "_reload_1_cover_open_side.png", new Vector3(0.7f, 0.25f, 0.3f), new Vector3(0.0f, -0.12f, 0.4f));
        yield return Until(0.5f); yield return Shot(tag + "_reload_2_new_box.png");
        yield return Until(ViewModel.PkmBeltAt); yield return Shot(tag + "_reload_3_belt_laid.png");
        yield return Until(ViewModel.PkmRackAt); yield return Shot(tag + "_reload_4_handle.png");
        while (gun.Reloading && Time.time - t0 < len + 2f) yield return null;
        log.WriteLine($"{tag} reload: {mBefore} -> {w.mag} rounds in the box, {Time.time - t0:F1} s (planned {len:F1} s)");
        yield return new WaitForSeconds(0.4f);
        gun.SetView(false); yield return new WaitForSeconds(0.6f);
        yield return Shot(tag + "_third_person.png");
        yield return InspectBody(tag + "_third_person_side.png", new Vector3(2.0f, 1.45f, 0.6f), new Vector3(0f, 1.3f, 0.3f));
        gun.SetView(true); HeroRoster.PkmOptic = 0; gun.switchTo = 0; yield return new WaitForSeconds(0.8f);
    }

    // THE STRICT RULE of what one man carries: a machine gun, one second weapon, one kind of grenade, a knife. For each
    // of the three loads every weapon is asked for in turn: the ones on him come to hand, the others are refused.
    IEnumerator Loadout()
    {
        var gun = player.GetComponent<WeaponController>(); var tm = player.GetComponent<TacticalMechanics>(); if (!gun) yield break;
        gun.externalInput = true; bool was = HeroRoster.Unrestricted; HeroRoster.Unrestricted = false; int ok = 0, cases = 0;
        string[] second = { "rifle", "RPG-7", "sniper rifle" }, nade = { "frag", "stun", "smoke" };
        for (int sw = 0; sw < 3; sw++)
        {
            HeroRoster.SecondWeapon = sw; HeroRoster.Grenade = sw; HeroRoster.MachineGun = sw % 2; gun.ApplyLoadout(); if (tm) tm.ApplyLoadoutGear();
            yield return new WaitForSeconds(0.8f);
            string drawn = ""; bool good = true;
            for (int w = 0; w < 5; w++)
            {
                gun.switchTo = w; yield return new WaitForSeconds(0.7f);
                bool has = gun.current == w, should = HeroRoster.Carries(w); if (has != should) good = false; if (has) drawn += gun.Get(w).name + ", ";
            }
            int fr = tm ? tm.FragCount : 0, fl = tm ? tm.FlashCount : 0, sm = tm ? tm.SmokeCount : 0;
            bool nadesOk = fr + fl + sm == HeroRoster.GrenadeCount && (sw == 0 ? fr : sw == 1 ? fl : sm) == HeroRoster.GrenadeCount;
            bool rpgOk = sw != 1 || gun.Get(4).mag + gun.Get(4).reserve == HeroRoster.RpgRounds;
            cases++; if (good && nadesOk && rpgOk) ok++;
            log.WriteLine($"loadout: machine gun + {second[sw]} + {nade[sw]} grenades: drawn [{drawn.TrimEnd(',', ' ')}], grenades frag {fr} / stun {fl} / smoke {sm}" + (sw == 1 ? $", rockets {gun.Get(4).mag + gun.Get(4).reserve}" : "") + $" - {(good && nadesOk && rpgOk ? "PASS" : "FAIL")}");
        }
        log.WriteLine($"loadout: {ok} of {cases} passed (weapons refused {WeaponController.Refused})");
        log.WriteLine("sounds recorded: " + CombatAudio.RecordedSummary());
        HeroRoster.Unrestricted = was; HeroRoster.SecondWeapon = 0; HeroRoster.Grenade = 0; HeroRoster.MachineGun = 0; gun.ApplyLoadout(); if (tm) tm.ApplyLoadoutGear();
        gun.switchTo = 0; yield return new WaitForSeconds(0.8f);
    }

    // the two machine guns side by side in profile, high over the town against the sky (the owner's photographs are
    // side views): the M249 above the PKM, both muzzles to the right, then each from the stock end and close up
    IEnumerator GunLook()
    {
        var mt = Camera.main.transform; var root = new GameObject("gun look").transform;
        root.position = player.transform.position + Vector3.up * 45f; root.rotation = Quaternion.identity;
        var pkm = GunFactory.PKM(root); pkm.localPosition = new Vector3(0, -0.16f, 0); pkm.localRotation = Quaternion.Euler(0, 90f, 0);
        var saw = GunFactory.M249(root); saw.localPosition = new Vector3(0, 0.16f, 0); saw.localRotation = Quaternion.Euler(0, 90f, 0);
        yield return null;
        log.WriteLine($"gun look: PKM {Length(pkm):F3} m long, M249 {Length(saw):F3} m");
        Vector3 W(Vector3 v) => mt.InverseTransformPoint(root.TransformPoint(v));
        yield return Inspect("gunlook_side.png", W(new Vector3(0.1f, 0.02f, -2.3f)), W(new Vector3(0.1f, 0, 0)));
        yield return Inspect("gunlook_stocks.png", W(new Vector3(-0.45f, 0.05f, -0.85f)), W(new Vector3(-0.45f, 0, 0)));
        yield return Inspect("gunlook_rear_quarter.png", W(new Vector3(-1.2f, 0.35f, -1.0f)), W(new Vector3(-0.2f, 0, 0)));
        yield return Inspect("gunlook_pkm_grip.png", W(new Vector3(-0.15f, -0.2f, -0.6f)), W(new Vector3(-0.15f, -0.24f, 0)));
        // the M249 alone, close, from both sides, against the owner's reference photograph; then with its 4x sight
        pkm.gameObject.SetActive(false);
        yield return Inspect("gunlook_m249_side.png", W(new Vector3(0.17f, 0.14f, -1.30f)), W(new Vector3(0.17f, 0.14f, 0)));
        yield return Inspect("gunlook_m249_other_side.png", W(new Vector3(0.17f, 0.14f, 1.30f)), W(new Vector3(0.17f, 0.14f, 0)));
        GunFactory.PkmSetOptic(saw, 3); yield return null;
        yield return Inspect("gunlook_m249_4x.png", W(new Vector3(-0.35f, 0.42f, -0.75f)), W(new Vector3(0.15f, 0.17f, 0)));
        yield return Inspect("gunlook_m249_stock.png", W(new Vector3(-0.30f, 0.10f, -0.55f)), W(new Vector3(-0.25f, 0.13f, 0)));
        Destroy(root.gameObject);
    }
    static float Length(Transform t)
    {
        bool any = false; var b = new Bounds();
        foreach (var r in t.GetComponentsInChildren<Renderer>()) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
        return any ? b.size.x : 0;
    }

    // the same drill with the M249 SAW in the hands
    // (15 Dec 2026, the casing brief) what a burst threw: every round its case, of the gun's calibre; links one a round from a
    // disintegrating belt and none from the PKM's / PKP's; the cases that came down, and the bounces that rang, by surface
    static string CaseLine(int rounds, int cal, bool links)
    {
        var c = GunFactory.Calibres[cal]; int rings = 0; var by = new System.Text.StringBuilder();
        for (int i = 0; i < SpentCase.Rings.Length; i++) if (SpentCase.Rings[i] > 0) { rings += SpentCase.Rings[i]; by.Append($" {(Surface)i} {SpentCase.Rings[i]}"); }
        bool ok = rounds > 0 && SpentCase.Thrown == rounds && SpentCase.LastCal == cal && SpentCase.Links == (links ? rounds : 0) && SpentCase.Landed >= 1 && rings >= 1;
        return $"cases {SpentCase.Thrown} of {c.name} ({c.len * 1000f:F1} mm, {(c.steel ? "lacquered steel" : "brass")}), {SpentCase.Landed} down, bounces heard{(rings > 0 ? by.ToString() : " none")}; links {SpentCase.Links} ({(links ? "disintegrating belt" : "belt not disintegrating: none")}) - {(ok ? "PASS" : "FAIL")}";
    }

    // every rifle in the armoury fires three: its own case
    IEnumerator RifleCases()
    {
        var gun = player.GetComponent<WeaponController>(); if (!gun) yield break;
        int keep = HeroRoster.Rifle; var w = gun.Get(0);
        for (int r = 0; r < GunFactoryAkKeysCount; r++)
        {
            if (!GunFactory.RifleInstalled(r)) { log.WriteLine($"rifle {r}: not installed"); continue; }
            HeroRoster.Rifle = r; gun.ApplyLoadout(); gun.switchTo = 0; yield return new WaitForSeconds(1.2f);
            w.mag = Mathf.Max(w.mag, 10); int m0 = w.mag; SpentCase.ResetStats();
            gun.fireHeld = true; yield return new WaitForSeconds(0.3f); gun.fireHeld = false; yield return new WaitForSeconds(0.9f);
            log.WriteLine($"rifle {(r == 0 ? "ak47" : GunFactory.AkKeys[r]),-7}: {m0 - w.mag} rounds; {CaseLine(m0 - w.mag, GunFactory.RifleCalibre(r), false)}");
            // (15 Dec 2026, owner) the rounds seen in its magazine: what the gun has left (a clear magazine its whole column,
            // an opaque one the top two the mouth shows); and on a reload from empty the one coming out empty, the fresh one full
            if (r > 0)
            {
                var vm = gun.View; bool clear = ViewModel.ClearMag(r); int want = clear ? w.mag : Mathf.Min(w.mag, 2);
                string key = GunFactory.AkKeys[r];
                if (clear) yield return Inspect($"rounds_{key}_{w.mag}_left.png", new Vector3(0.42f, -0.12f, 0.22f), new Vector3(0.0f, -0.20f, 0.36f));
                int left = w.mag; w.mag = 0; yield return null; yield return null; int drawnEmpty = vm.RoundsDrawn;
                gun.reloadPressed = true; yield return null; yield return null; float t0 = Time.time, len = gun.ReloadLen(false);
                while (Time.time - t0 < len * 0.42f) yield return null;
                int outDrawn = vm.RoundsDrawn, spareDrawn = vm.SpareRoundsDrawn;
                if (clear) yield return Inspect($"rounds_{key}_reload.png", new Vector3(0.42f, -0.12f, 0.22f), new Vector3(0.0f, -0.24f, 0.36f));
                while (gun.Reloading && Time.time - t0 < len + 2f) yield return null; yield return null; yield return null;
                int full = vm.RoundsDrawn, wantFull = clear ? w.mag : Mathf.Min(w.mag, 2);
                bool ok = vm.RoundsDrawn >= 0 && outDrawn == 0 && drawnEmpty == 0 && spareDrawn == (clear ? Mathf.Min(w.magSize, ViewModel.ClearMagCap(r)) : 2) && full == wantFull;
                log.WriteLine($"   rounds in its magazine ({(clear ? "clear: the whole column" : "opaque: the top two")}): {left} left -> {Mathf.Min(left, clear ? 99 : 2)} drawn; empty {drawnEmpty}; on the reload the one coming out {outDrawn}, the fresh one {spareDrawn}; after it {full} of {w.mag} - {(ok ? "PASS" : "FAIL")}");
            }
        }
        HeroRoster.Rifle = keep; gun.ApplyLoadout(); yield return new WaitForSeconds(0.5f);
    }
    static int GunFactoryAkKeysCount => GunFactory.AkKeys.Length;

    IEnumerator Saw()
    {
        var gun = player.GetComponent<WeaponController>(); if (!gun) yield break;
        HeroRoster.MachineGun = 1; gun.ApplyLoadout(); yield return new WaitForSeconds(0.5f);
        yield return Pkm("m249");
        HeroRoster.MachineGun = 2; gun.ApplyLoadout(); yield return new WaitForSeconds(0.5f);
        yield return Pkm("hk_mg5");       // (15 Dec 2026: its belt drawn in, its machined sights)
        HeroRoster.MachineGun = 0; gun.ApplyLoadout(); yield return new WaitForSeconds(0.5f);
    }

    IEnumerator Moves(WeaponController gun)
    {
        var anim = player.GetComponentInChildren<Animator>();
        Vector3 side = new(2.4f, 0.9f, 1.2f), sideAt = new(0f, 0.35f, 0.4f), front = new(0.6f, 1.2f, 3.2f), frontAt = new(0f, 0.6f, 0f);
        string State() { var c = anim.GetCurrentAnimatorClipInfo(0); var s = anim.GetCurrentAnimatorStateInfo(0); return (c.Length > 0 ? c[0].clip.name : "-") + (anim.IsInTransition(0) ? " (blending)" : ""); }
        IEnumerator Pic(string name, Vector3 from, Vector3 at) { yield return InspectBody($"move_{name}.png", from, at); log.WriteLine($"move {name}: {State()}, layer 1 weight {(anim.layerCount > 1 ? anim.GetLayerWeight(1) : 0):F2}, stamina {player.Stamina:F2}, kit {player.GearKg:F1} kg"); log.Flush(); }
        player.moveInput = Vector2.zero; player.sprint = false; player.crouch = false; player.prone = false;
        yield return new WaitForSeconds(0.6f);
        yield return Pic("1_stand", side, frontAt);
        // the player from the front: whole, and his face
        yield return InspectBody("move_0_front.png", new Vector3(0.25f, 1.3f, 3.1f), new Vector3(0f, 0.95f, 0f));
        yield return InspectBody("move_0_face.png", new Vector3(0.12f, 1.62f, 0.95f), new Vector3(0f, 1.52f, 0f));
        // our uniform beside the enemy's (the enemy put there for the picture and stopped)
        var spn = FindFirstObjectByType<EnemySpawner>();
        if (spn && spn.enemyPrefab)
        {
            var foe = Instantiate(spn.enemyPrefab, player.transform.TransformPoint(new Vector3(1.6f, 0, 0.4f)), player.transform.rotation);
            yield return null; yield return null;
            foreach (var mb in foe.GetComponents<MonoBehaviour>()) mb.enabled = false;
            var ag = foe.GetComponent<UnityEngine.AI.NavMeshAgent>(); if (ag) ag.enabled = false;
            yield return new WaitForSeconds(0.3f);
            yield return InspectBody("move_0_sides.png", new Vector3(0.8f, 1.3f, 4.6f), new Vector3(0.8f, 0.95f, 0f));
            Destroy(foe); yield return null;
        }
        // getting down
        player.prone = true; yield return new WaitForSeconds(0.45f);
        yield return Pic("2_going_down", side, sideAt);
        yield return new WaitForSeconds(1.6f);
        yield return Pic("3_prone", side, sideAt);
        yield return Pic("3_prone_front", front, sideAt);
        // crawling
        player.moveInput = Vector2.up; yield return new WaitForSeconds(1.4f);
        yield return Pic("4_crawl", side, sideAt);
        player.moveInput = Vector2.down; yield return new WaitForSeconds(1.2f);
        yield return Pic("4_crawl_back", side, sideAt);
        player.moveInput = Vector2.zero; yield return new WaitForSeconds(0.8f);
        // firing lying down
        for (float t = 0; t < 0.5f; t += Time.deltaTime) { WeaponController.LastShotTime = Time.time; yield return null; }
        yield return Pic("5_prone_fire", side, sideAt);
        yield return new WaitForSeconds(0.6f);
        // reloading lying down
        if (gun) { gun.reloadPressed = true; yield return new WaitForSeconds(1.2f); yield return Pic("6_prone_reload", side, sideAt); yield return new WaitForSeconds(gun.ReloadDuration); }
        // throwing lying down
        player.throwUntil = Time.time + 1.2f; yield return new WaitForSeconds(0.3f);
        yield return Pic("7_prone_throw", side, sideAt);
        yield return new WaitForSeconds(1.2f);
        // turning round lying down
        cam.yaw += 70f; yield return new WaitForSeconds(0.35f);
        yield return Pic("8_prone_turn", side, sideAt);
        yield return new WaitForSeconds(1.2f);
        // getting up
        player.prone = false; player.crouch = true; yield return new WaitForSeconds(0.6f);
        yield return Pic("9_getting_up", side, sideAt);
        yield return new WaitForSeconds(1.2f);
        player.crouch = false; yield return new WaitForSeconds(0.8f);
        // turning on the spot standing
        cam.yaw += 100f; yield return new WaitForSeconds(0.25f);
        yield return Pic("10_turn", side, frontAt);
        yield return new WaitForSeconds(1f);
        // reloading standing
        if (gun) { gun.reloadPressed = true; yield return new WaitForSeconds(1.0f); yield return Pic("11_reload", front, frontAt); yield return new WaitForSeconds(gun.ReloadDuration); }
        // running slide
        player.moveInput = Vector2.up; player.sprint = true; yield return new WaitForSeconds(1.6f);
        player.crouch = true; yield return new WaitForSeconds(0.3f);
        yield return Pic("12_slide", side, sideAt);
        yield return new WaitForSeconds(0.7f);
        player.sprint = false; player.moveInput = Vector2.zero; yield return new WaitForSeconds(0.5f);
        yield return Pic("13_after_slide", side, frontAt);
        player.crouch = false; yield return new WaitForSeconds(0.8f);
        // vault (the body only; the carry over a wall needs the keyboard)
        player.BeginVault(); yield return new WaitForSeconds(0.25f);
        yield return Pic("14_vault", side, frontAt);
        yield return new WaitForSeconds(1.5f);
        // stamina: a long sprint
        player.moveInput = Vector2.up; player.sprint = true;
        float s0 = player.Stamina, t0 = Time.time; while (!player.Exhausted && Time.time - t0 < 20f) yield return null;
        log.WriteLine($"stamina: {s0:F2} -> spent after {Time.time - t0:F1} s of sprinting (kit {player.GearKg:F1} kg), sprinting now {player.Sprinting}");
        yield return Shot("move_15_stamina_hud.png");
        player.sprint = false; player.moveInput = Vector2.zero; t0 = Time.time;
        while (player.Exhausted && Time.time - t0 < 20f) yield return null;
        log.WriteLine($"stamina: can sprint again after {Time.time - t0:F1} s"); log.Flush();
    }

    IEnumerator Swim()
    {
        var hp = player.GetComponent<PlayerHealth>(); var gun = player.GetComponent<WeaponController>(); if (!hp || !gun) yield break;
        var cc = player.GetComponent<CharacterController>();
        // a spot on the dry sand, and the way to the water from it (the beach meshes the seafront generator made)
        Vector3 sand = Vector3.zero, toSea = Vector3.zero; bool ok = false;
        var dry = GameObject.Find("Beach dry"); var wet = GameObject.Find("Beach wet");
        if (dry && wet)
        {
            float sd = 1e9f;
            foreach (var v in dry.GetComponent<MeshFilter>().sharedMesh.vertices) { var w = dry.transform.TransformPoint(v); float d = Vector3.Distance(w, startPos); if (w.y > 0.15f && w.y < 0.55f && d < sd) { sd = d; sand = w; } }      // low on the beach, past the sea wall and its rail
            Vector3 edge = sand; float ed = 1e9f;
            foreach (var v in wet.GetComponent<MeshFilter>().sharedMesh.vertices) { var w = wet.transform.TransformPoint(v); float d = Vector3.Distance(w, sand); if (d < ed) { ed = d; edge = w; } }
            toSea = Vector3.ProjectOnPlane(edge - sand, Vector3.up).normalized; ok = sd < 1e8f && toSea != Vector3.zero;
            // make sure that way really gets deep
            if (ok) { var q = sand + toSea * (ed + 25f); ok = !Physics.Raycast(new Vector3(q.x, 8, q.z), Vector3.down, out var g2, 40f) || g2.point.y < -1.8f; if (!ok) log.WriteLine($"swim: 25 m past the water's edge the bottom is at {g2.point.y:F1}"); }
        }
        bool inWater = false;
        if (!ok)
        {
            // (10 Dec 2026: the stage has a harbour and no beach) straight into the nearest deep water, a few metres out
            for (float rr = 20f; rr < 700f && !ok; rr += 20f)
                for (int ang = 0; ang < 36 && !ok; ang++)
                {
                    var dir = Quaternion.Euler(0, ang * 10f, 0) * Vector3.forward; var q = startPos + dir * rr;
                    bool deep = !Physics.Raycast(new Vector3(q.x, 40, q.z), Vector3.down, out var gq, 80f) || gq.point.y < PlayerController.WaterLevel - 2.2f;
                    var q2 = q + dir * 12f;
                    bool deeper = !Physics.Raycast(new Vector3(q2.x, 40, q2.z), Vector3.down, out var gq2, 80f) || gq2.point.y < PlayerController.WaterLevel - 2.2f;
                    if (deep && deeper) { sand = new Vector3(q.x, PlayerController.WaterLevel - 1.1f, q.z); toSea = dir; ok = inWater = true; }
                }
            log.WriteLine(ok ? $"swim: no beach - into the water at {sand}, {(sand - startPos).magnitude:F0} m from the start" : "swim: no beach and no deep water found");
        }
        if (!ok) yield break;
        hp.invulnerable = true;
        // stand clear of the sea wall the sand runs up to: a few metres down the beach, on whatever is underfoot there
        var down = sand + toSea * 5f;
        if (!inWater && Physics.Raycast(new Vector3(down.x, 6, down.z), Vector3.down, out var gs, 12f) && gs.point.y > PlayerController.WaterLevel) sand = gs.point;
        log.WriteLine($"swim: starting on the sand at {sand}, the sea towards {toSea}");
        cc.enabled = false; player.transform.position = sand + Vector3.up * 0.1f; cc.enabled = true;
        cam.yaw = Mathf.Atan2(toSea.x, toSea.z) * Mathf.Rad2Deg; cam.pitch = 6f;
        gun.switchTo = 0; yield return new WaitForSeconds(0.6f);
        player.moveInput = Vector2.up; float t0 = Time.time, wadeDepth = 0, swamAt = -1; bool shotWade = false;
        while (Time.time - t0 < 30f && !player.Swimming)
        {
            wadeDepth = player.WaterDepth;
            if (!shotWade && wadeDepth > 0.7f) { shotWade = true; yield return Shot("swim_wading.png"); }
            yield return null;
        }
        swamAt = Time.time - t0;
        log.WriteLine($"swim: walked in for {swamAt:F1} s, water {wadeDepth:F2} m up him when he started to swim (swimming {player.Swimming})");
        yield return new WaitForSeconds(1.2f);
        var a0 = player.transform.position; float sw0 = Time.time;
        yield return new WaitForSeconds(2.5f);
        yield return Shot("swim_fp.png");
        { var ec = Camera.main.transform; foreach (var rr in FindObjectsByType<Renderer>(FindObjectsInactive.Exclude)) { if (!rr.enabled || !rr.isVisible || rr.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly || rr.bounds.size.magnitude > 3f || Vector3.Distance(rr.bounds.ClosestPoint(ec.position), ec.position) > 1.6f) continue; string pth = rr.name; for (var up = rr.transform.parent; up; up = up.parent) pth = up.name + "/" + pth; log.WriteLine($"swim: near the eye: {pth} [{(rr.sharedMaterial ? rr.sharedMaterial.name : "-")}] layer {rr.gameObject.layer} at {ec.InverseTransformPoint(rr.bounds.center):F2} size {rr.bounds.size:F2}"); } }
        // the stroke through one cycle, seen from his eyes (owner, 10 Dec 2026: no hand into the camera)
        ViewModel.SwimNearest = 9f;
        { float ph0 = player.SwimPhase; for (int f = 0; f < 6; f++) { float want = ph0 + (f + 1) * Mathf.PI / 3f; float w0 = Time.time; while (player.SwimPhase < want && Time.time - w0 < 4f) yield return null; yield return Shot($"swim_fp_stroke_{f}.png"); } }
        log.WriteLine($"swim: over a stroke the nearest hand came {ViewModel.SwimNearest * 100f:F0} cm from the eye (28 at least) - {(ViewModel.SwimNearest >= 0.279f ? "PASS" : "FAIL")}");
        float v1 = Vector3.Distance(a0, player.transform.position) / (Time.time - sw0);
        player.sprint = true; var a1 = player.transform.position; sw0 = Time.time;
        yield return new WaitForSeconds(3f);
        float v2 = Vector3.Distance(a1, player.transform.position) / (Time.time - sw0);
        yield return Shot("swim_fp_fast.png");
        float eyeAbove = Camera.main.transform.position.y - PlayerController.WaterLevel;
        log.WriteLine($"swim: {v1:F2} m/s, sprinting {v2:F2} m/s; eyes {eyeAbove:F2} m above the water, rifle slung {gun.RifleSlung}, breath {hp.Breath:F2}, health {hp.Health:F0}, dead {hp.Dead}");
        gun.fireHeld = true; int mag0 = gun.W.mag; yield return new WaitForSeconds(0.4f); gun.fireHeld = false;
        log.WriteLine($"swim: tried to fire in the water: rounds used {mag0 - gun.W.mag} (must be 0)");
        player.sprint = false;
        gun.SetView(false); yield return new WaitForSeconds(1.2f);
        yield return Shot("swim_tp.png");
        for (int i = 0; i < 4; i++) { yield return InspectBody($"swim_side_{i}.png", new Vector3(2.6f, 2.0f, 0.2f), new Vector3(0f, 1.25f, -0.2f)); yield return new WaitForSeconds(0.3f); }
        gun.SetView(true);
        // a long float: he must not drown
        player.moveInput = Vector2.zero; yield return new WaitForSeconds(9f);
        log.WriteLine($"swim: after 9 s treading water: breath {hp.Breath:F2}, health {hp.Health:F0}, dead {hp.Dead}");
        yield return Shot("swim_treading.png");
        // back to the beach
        cam.yaw += 180f; player.moveInput = Vector2.up; player.sprint = true; t0 = Time.time;
        while (Time.time - t0 < 40f && (player.Swimming || player.WaterDepth > 0.05f)) yield return null;
        player.sprint = false; yield return new WaitForSeconds(0.8f); player.moveInput = Vector2.zero;
        yield return new WaitForSeconds(0.6f);
        yield return Shot("swim_ashore.png");
        log.WriteLine($"swim: back on the sand after {Time.time - t0:F1} s: swimming {player.Swimming}, rifle slung {gun.RifleSlung}, water depth {player.WaterDepth:F2}, health {hp.Health:F0}");
        log.Flush();
    }

    // the seafront from where you start: the sea and beach, along the promenade, the palm median
    IEnumerator SeafrontShots()
    {
        var wet = GameObject.Find("Beach wet");
        if (wet)
        {
            var mf = wet.GetComponent<MeshFilter>(); Vector3 best = Vector3.zero; float bd = 1e9f;
            foreach (var v in mf.sharedMesh.vertices) { var w = wet.transform.TransformPoint(v); float d = Vector3.Distance(w, player.transform.position); if (d < bd) { bd = d; best = w; } }
            LookAt(best + Vector3.down * 0.5f);
            yield return new WaitForSeconds(0.6f);
            yield return Shot("seafront_sea.png");
            var to = best - player.transform.position; to.y = 0;
            LookAt(player.transform.position + Quaternion.Euler(0, 70f, 0) * to.normalized * 40f + Vector3.up * 1.0f);
            yield return new WaitForSeconds(0.6f);
            yield return Shot("seafront_along.png");
            LookAt(player.transform.position + Quaternion.Euler(0, -70f, 0) * to.normalized * 40f + Vector3.up * 1.0f);
            yield return new WaitForSeconds(0.6f);
            yield return Shot("seafront_along2.png");
            log.WriteLine($"seafront: beach water edge {bd:F0} m from the start");
            // down on the sand, looking along the shore
            var dry = GameObject.Find("Beach dry");
            if (dry)
            {
                Vector3 sand = Vector3.zero; float sd = 1e9f;
                foreach (var v in dry.GetComponent<MeshFilter>().sharedMesh.vertices) { var w = dry.transform.TransformPoint(v); float d = Vector3.Distance(w, best); if (d < sd && w.y > 0.15f) { sd = d; sand = w; } }
                var keep = player.transform.position; var cc = player.GetComponent<CharacterController>();
                cc.enabled = false; player.transform.position = sand + Vector3.up * 0.1f; cc.enabled = true;
                yield return new WaitForSeconds(0.4f);
                var along = Vector3.Cross(Vector3.up, (best - sand).normalized);
                LookAt(sand + along * 30f + (best - sand).normalized * 6f);
                yield return new WaitForSeconds(0.6f);
                yield return Shot("seafront_beach.png");
                cc.enabled = false; player.transform.position = keep; cc.enabled = true;
                yield return new WaitForSeconds(0.3f);
            }
        }
        MeshRenderer median = null; float md = 1e9f;
        foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            if (r.sharedMaterial && r.sharedMaterial.name.StartsWith("Seafront_MedianGrass")) { float d = Vector3.Distance(r.bounds.center, player.transform.position); if (d < md) { md = d; median = r; } }
        var crowns = GameObject.Find("Palms");
        if (crowns && crowns.transform.childCount > 0)
        {
            Transform near = null; float nd = 1e9f;
            foreach (Transform c in crowns.transform) { float d = Vector3.Distance(c.position, player.transform.position); if (d > 6 && d < nd) { nd = d; near = c; } }
            if (near) { LookAt(near.position - Vector3.up * 2f); yield return new WaitForSeconds(0.6f); yield return Shot("seafront_palm.png"); log.WriteLine($"palms {crowns.transform.childCount}, nearest {nd:F0} m"); }
        }
        if (median) log.WriteLine($"median nearest {md:F0} m");
        log.Flush();
    }

    IEnumerator Run()
    {
        yield return new WaitForSeconds(1.5f);
        var health = player.GetComponent<PlayerHealth>(); if (health) health.invulnerable = true;
        if (System.Environment.CommandLine.Contains("-swimonly"))
        {
            foreach (var en in EnemyAI.All.ToArray()) if (en) Destroy(en.gameObject);
            var sp1 = FindFirstObjectByType<EnemySpawner>(); if (sp1) sp1.enabled = false;
            var w1 = player.GetComponent<WeaponController>(); if (w1) w1.externalInput = true;
            yield return Swim();
            log.WriteLine("done"); log.Close();
            Application.Quit(); yield break;
        }
        if (System.Environment.CommandLine.Contains("-stuckonly") || System.Environment.CommandLine.Contains("-pkmonly"))
        {
            foreach (var en in EnemyAI.All.ToArray()) if (en) Destroy(en.gameObject);
            var sp2 = FindFirstObjectByType<EnemySpawner>(); if (sp2) sp2.enabled = false;
            if (System.Environment.CommandLine.Contains("-pkmonly")) { yield return GunLook(); yield return Pkm(); yield return Saw(); yield return Loadout(); yield return RifleCases(); } else
            yield return NeverStuck();
            log.WriteLine("done"); log.Close();
            Application.Quit(); yield break;
        }
        if (System.Environment.CommandLine.Contains("-shopshot"))
        {
            // the shops the shop pass opened: one of each trade, from the street and from inside; then the grenades in hand
            foreach (var en in EnemyAI.All.ToArray()) if (en) Destroy(en.gameObject);
            var sp0 = FindFirstObjectByType<EnemySpawner>(); if (sp0) sp0.enabled = false;
            var pcc0 = player.GetComponent<CharacterController>();
            log.WriteLine("[shops] " + ShopFront.Summary);
            int walk = ShopFront.All.Count(s => UnityEngine.AI.NavMesh.SamplePosition(s.inside, out _, 0.6f, UnityEngine.AI.NavMesh.AllAreas));
            log.WriteLine($"shops walkable inside: {walk} of {ShopFront.All.Count} - {(walk == ShopFront.All.Count ? "PASS" : "FAIL")}");
            var picks = ShopFront.All.GroupBy(s => s.kind).Select(g => g.First()).Take(5).ToList();
            int si = 0;
            foreach (var s in picks)
            {
                var outv = s.transform.forward; outv.y = 0; outv.Normalize();
                bool nav = UnityEngine.AI.NavMesh.SamplePosition(s.inside, out var nh, 0.6f, UnityEngine.AI.NavMesh.AllAreas);
                log.WriteLine($"shop {si}: {s.kind} {s.mode} {s.width:F1} x {s.depth:F1} m at {s.transform.position.x:F0} {s.transform.position.z:F0}, walkable inside: {(nav ? "yes" : "NO")}");
                foreach (var (tag, at, look) in new[] { ("street", s.transform.position + outv * 5.5f, -outv), ("inside", s.inside - outv * 0.2f, -outv), ("out", s.inside, outv) })
                {
                    pcc0.enabled = false; player.transform.position = at + Vector3.up * 0.05f; pcc0.enabled = true; player.moveInput = Vector2.zero;
                    cam.yaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg; cam.pitch = tag == "street" ? 6f : 0f;
                    yield return new WaitForSeconds(1.0f);
                    yield return Shot($"shop_{si}_{s.kind.ToString().ToLowerInvariant()}_{tag}.png");
                }
                si++;
            }
            // the grenades in hand, at their new size: frag, stun, smoke
            var gunN = player.GetComponent<WeaponController>(); var tmN = player.GetComponent<TacticalMechanics>();
            pcc0.enabled = false; player.transform.position = startPos; pcc0.enabled = true; cam.yaw = startYaw; cam.pitch = 0f;
            bool wasU = HeroRoster.Unrestricted; HeroRoster.Unrestricted = false;
            for (int g = 0; g < 3; g++)
            {
                HeroRoster.Grenade = g; if (tmN) tmN.ApplyLoadoutGear();
                if (gunN) { gunN.SelectSlot(0); yield return new WaitForSeconds(1.2f); gunN.SelectSlot(WeaponController.Nade); }
                yield return new WaitForSeconds(1.6f);
                yield return Shot($"nade_in_hand_{g}.png");
            }
            HeroRoster.Unrestricted = wasU; HeroRoster.Grenade = 0;
            log.WriteLine("done"); log.Close();
            Application.Quit(); yield break;
        }
        if (System.Environment.CommandLine.Contains("-skyprobe"))
        {
            // anything drawn up in the air with nothing under it and nothing beside it, once the game has run a while
            // (runtime pieces included), and a look up at each smoke column from the street
            yield return new WaitForSeconds(20f);
            foreach (var en in EnemyAI.All.ToArray()) if (en) Destroy(en.gameObject);
            var spS = FindFirstObjectByType<EnemySpawner>(); if (spS) spS.enabled = false;
            Physics.SyncTransforms();
            int seen = 0, odd = 0;
            foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                var b = r.bounds; if (b.min.y < 5f || b.size.magnitude > 80f) continue;
                if (r.transform.IsChildOf(player.transform) || (Camera.main && r.transform.IsChildOf(Camera.main.transform))) continue;
                seen++;
                var self = r.transform;
                bool under = false;
                foreach (var o in new[] { Vector2.zero, new Vector2(-0.4f, -0.4f), new Vector2(0.4f, -0.4f), new Vector2(-0.4f, 0.4f), new Vector2(0.4f, 0.4f) })
                {
                    var p = new Vector3(b.center.x + o.x * b.size.x, b.min.y + 0.05f, b.center.z + o.y * b.size.z);
                    foreach (var h in Physics.RaycastAll(p, Vector3.down, 1.25f)) if (!h.collider.transform.IsChildOf(self)) { under = true; break; }
                    if (under) break;
                }
                if (under) continue;
                bool beside = false;
                foreach (var c in Physics.OverlapBox(b.center, b.extents + Vector3.one * 0.3f)) if (!c.transform.IsChildOf(self)) { beside = true; break; }
                if (beside) continue;
                var mf = r.GetComponent<MeshFilter>();
                if (mf && mf.sharedMesh && mf.sharedMesh.vertexCount == 0) continue;
                odd++;
                string path = r.name; for (var t = r.transform.parent; t; t = t.parent) path = t.name + "/" + path;
                log.WriteLine($"[sky] {path} | {r.GetType().Name} | mats={string.Join(",", r.sharedMaterials.Select(m => m ? m.name + "(" + (m.shader ? m.shader.name : "-") + ")" : "null"))} | mesh={(mf && mf.sharedMesh ? mf.sharedMesh.name + " v" + mf.sharedMesh.vertexCount : "-")} | y {b.min.y:F1}-{b.max.y:F1} size {b.size} centre {b.center}");
            }
            log.WriteLine($"[sky] {seen} renderers above 5 m, {odd} hanging in the air");
            log.WriteLine($"[sky] hidden past the battle area: {MapBoundary.Hidden} renderers; orphan half-quad slivers taken out of cut city meshes: {CutSlivers.Removed} in {CutSlivers.Meshes} meshes");
            var atm = FindFirstObjectByType<Atmosphere>();
            var pccS = player.GetComponent<CharacterController>();
            // fixed looks: the roofline where a cornice sliver stuck out, the balcony slabs over (12,-186), and north
            // over the smoke towards where the far domed church stood (about 1 km out)
            var looks = new[] { (new Vector3(3, 0, -176), new Vector3(14, 12.9f, -181), "sky_roof_plank.png"),
                                (new Vector3(3, 0, -176), new Vector3(14, 9.6f, -185), "sky_balcony_slabs.png"),
                                (new Vector3(20, 0, 205), new Vector3(314, 22f, 1012), "sky_north_over_smoke.png"),
                                (new Vector3(160, 0, 205), new Vector3(314, 22f, 1012), "sky_north_over_smoke_b.png"),
                                (new Vector3(-80, 0, 205), new Vector3(314, 22f, 1012), "sky_north_over_smoke_c.png") };
            foreach (var (from, to0, file) in looks)
            {
                // a street spot with open sky over it (not the floor inside a closed building, whose walls face outwards and vanish from inside)
                UnityEngine.AI.NavMeshHit nh0 = default; bool open = false;
                for (int k = 0; k < 40 && !open; k++)
                {
                    var q = from + (k == 0 ? Vector3.zero : Quaternion.Euler(0, k * 37f, 0) * Vector3.forward * (2f + k * 0.6f));
                    if (!UnityEngine.AI.NavMesh.SamplePosition(q, out nh0, 4f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                    open = !Physics.Raycast(nh0.position + Vector3.up * 2f, Vector3.up, 60f);
                }
                if (!open) { log.WriteLine($"[sky] {file}: no open street near {from}"); continue; }
                pccS.enabled = false; player.transform.position = nh0.position + Vector3.up * 0.05f; pccS.enabled = true; player.moveInput = Vector2.zero;
                var to = to0 - (nh0.position + Vector3.up * 1.7f);
                cam.yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg; cam.pitch = -Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg;
                yield return new WaitForSeconds(1.2f);
                log.WriteLine($"[sky] {file} from {nh0.position:F0}");
                yield return Shot(file);
                // what is under a few spots of the picture (fractions of the screen, from the top left)
                var spots = file == "sky_roof_plank.png" ? new[] { new Vector2(0.21f, 0.56f), new Vector2(0.23f, 0.565f), new Vector2(0.19f, 0.55f), new Vector2(0.65f, 0.745f) }
                          : file == "sky_north_over_smoke_b.png" ? new[] { new Vector2(0.5f, 0.05f), new Vector2(0.7f, 0.1f) }
                          : file == "sky_column_0.png" ? new[] { new Vector2(0.5f, 0.2f) } : new Vector2[0];
                if (Camera.main)
                    foreach (var sp in spots)
                    {
                        var ray = Camera.main.ViewportPointToRay(new Vector3(sp.x, 1f - sp.y, 0));
                        log.WriteLine($"[sky] ray {file} {sp}: {ray.origin.x:F3} {ray.origin.y:F3} {ray.origin.z:F3} {ray.direction.x:F5} {ray.direction.y:F5} {ray.direction.z:F5}");
                        // triangle by triangle through every mesh that can be read at run time (made in play, not batched)
                        float bestT = 1e9f; string bestN = "none";
                        foreach (var mfr in FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
                        {
                            var rr = mfr.GetComponent<Renderer>(); var mm = mfr.sharedMesh;
                            if (!rr || !rr.enabled || !mm || !mm.isReadable || !rr.bounds.IntersectRay(ray, out var bdd) || bdd > bestT) continue;
                            var vv = mm.vertices; var M4 = mfr.transform.localToWorldMatrix;
                            for (int sm = 0; sm < mm.subMeshCount; sm++)
                            {
                                var tt3 = mm.GetTriangles(sm);
                                for (int q = 0; q < tt3.Length; q += 3)
                                {
                                    Vector3 A = M4.MultiplyPoint3x4(vv[tt3[q]]), B = M4.MultiplyPoint3x4(vv[tt3[q + 1]]), C = M4.MultiplyPoint3x4(vv[tt3[q + 2]]);
                                    var e1 = B - A; var e2 = C - A; var pv = Vector3.Cross(ray.direction, e2); float det = Vector3.Dot(e1, pv);
                                    if (Mathf.Abs(det) < 1e-9f) continue; float inv = 1f / det; var tv = ray.origin - A;
                                    float u = Vector3.Dot(tv, pv) * inv; if (u < 0 || u > 1) continue;
                                    var qv = Vector3.Cross(tv, e1); float wq = Vector3.Dot(ray.direction, qv) * inv; if (wq < 0 || u + wq > 1) continue;
                                    float dq = Vector3.Dot(e2, qv) * inv; if (dq > 0.5f && dq < bestT)
                                    {
                                        bestT = dq; string pth2 = mfr.name; for (var tt = mfr.transform.parent; tt; tt = tt.parent) pth2 = tt.name + "/" + pth2;
                                        bestN = $"{pth2} mesh={mm.name} mat={(rr.sharedMaterials.Length > sm && rr.sharedMaterials[sm] ? rr.sharedMaterials[sm].name : "-")} tri {A:F2} {B:F2} {C:F2}";
                                    }
                                }
                            }
                        }
                        log.WriteLine($"[sky] trace {sp}: {(bestT < 1e8f ? bestT.ToString("F1") + " m " : "")}{bestN}");
                        foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                        {
                            if (!r.enabled || r is ParticleSystemRenderer || !r.bounds.IntersectRay(ray, out var bd) || bd > 120f || r.bounds.size.magnitude > 60f) continue;
                            string pth = r.name; for (var tt = r.transform.parent; tt; tt = tt.parent) pth = tt.name + "/" + pth;
                            var mfp = r.GetComponent<MeshFilter>();
                            log.WriteLine($"[sky] pick {sp}: {pth} | {r.GetType().Name} | mats={string.Join(",", r.sharedMaterials.Select(m => m ? m.name : "null"))} | mesh={(mfp && mfp.sharedMesh ? mfp.sharedMesh.name : "-")} | entry {bd:F1} m | bounds {r.bounds.center} {r.bounds.size}");
                        }
                    }
            }
            int ci = 0;
            if (atm) foreach (var s in atm.smoke)
            {
                // a street point 25-45 m away with a clear view of the top of the column
                Vector3 best = Vector3.zero; bool got = false;
                for (int k = 0; k < 24 && !got; k++)
                {
                    float a = k * 15f * Mathf.Deg2Rad, d = 28f + (k % 3) * 8f;
                    var q = new Vector3(s.x + Mathf.Cos(a) * d, 0, s.z + Mathf.Sin(a) * d);
                    if (!UnityEngine.AI.NavMesh.SamplePosition(q, out var nh, 3f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                    var eye = nh.position + Vector3.up * 1.7f;
                    if (Physics.Linecast(eye, s + Vector3.up * 8f)) continue;
                    best = nh.position; got = true;
                }
                log.WriteLine($"[sky] smoke column {ci} at {s}: view from {(got ? best.ToString("F0") : "none")}");
                if (got)
                {
                    pccS.enabled = false; player.transform.position = best + Vector3.up * 0.05f; pccS.enabled = true; player.moveInput = Vector2.zero;
                    var to = s + Vector3.up * 8f - (best + Vector3.up * 1.7f);
                    cam.yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg; cam.pitch = -Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg;
                    yield return new WaitForSeconds(1.2f);
                    yield return Shot($"sky_column_{ci}.png");
                }
                ci++;
            }
            log.WriteLine("done"); log.Close();
            Application.Quit(); yield break;
        }
        if (System.Environment.CommandLine.Contains("-facetprobe"))
        {
            // (owner, 16 Dec 2026: "black patches on cars, buildings and men, the game looks like a primitive cartoon") the same close
            // views of a man, a car and shopfronts, an enemy, and a street, with one part of the light changed at a time
            var spL = FindFirstObjectByType<EnemySpawner>(); if (spL) spL.enabled = false;
            // (nobody's hand on the probe: in its first run the keyboard turned the clock and fired the gun between two shots)
            foreach (var dv in UnityEngine.InputSystem.InputSystem.devices.ToArray()) UnityEngine.InputSystem.InputSystem.DisableDevice(dv);
            var keepE = EnemyAI.All.FirstOrDefault(e => e);
            if (!keepE) { var tpl = FindFirstObjectByType<EnemyAI>(FindObjectsInactive.Include); if (tpl) { keepE = Instantiate(tpl, player.transform.position + Vector3.right * 30f, Quaternion.identity); keepE.gameObject.SetActive(true); yield return new WaitForSeconds(0.5f); } }
            log.WriteLine($"[look] enemy for the close view: {(keepE ? keepE.name : "none")}");
            foreach (var en in EnemyAI.All.ToArray()) if (en && en != keepE) Destroy(en.gameObject);
            if (keepE) { keepE.enabled = false; var ag = keepE.GetComponent<UnityEngine.AI.NavMeshAgent>(); if (ag) ag.enabled = false; }
            var ccL = player.GetComponent<CharacterController>(); var home = player.transform.position;
            void Go(Vector3 p) { ccL.enabled = false; player.transform.position = p; ccL.enabled = true; }
            var tsys = TimeOfDaySystem.Instance; var gunL = FindFirstObjectByType<WeaponController>();
            float tHour = 16.5f; int tIdx = 2; if (System.Environment.CommandLine.Contains("-facetnoon")) { tHour = 12.5f; tIdx = 1; }
            { var al = System.Environment.GetCommandLineArgs(); int fi = System.Array.IndexOf(al, "-facettime"); if (fi >= 0 && fi + 1 < al.Length && int.TryParse(al[fi + 1], out var ft)) { tIdx = Mathf.Clamp(ft, 0, 4); tHour = new[] { 6.25f, 12.5f, 16.5f, 18.75f, 0.17f }[tIdx]; } }
            bool fastL = System.Environment.CommandLine.Contains("-facetfast"); var namesSeen = new System.Collections.Generic.HashSet<string>();
            TimeOfDay.Set(tIdx, true); if (tsys) tsys.hours = tHour; yield return new WaitForSeconds(2.5f);
            var prL = tsys ? tsys.profiles[tIdx] : null; var sunL2 = RenderSettings.sun;
            log.WriteLine("[look] " + (tsys ? tsys.Line() : "no clock"));
            float ssR = prL ? prL.ssaoRadius : 0, ssI = prL ? prL.ssaoIntensity : 0, ssD = prL ? prL.ssaoDirect : 0, con = prL ? prL.contrast : 0;
            void SS(float r, float i, float dd) { prL.ssaoRadius = r; prL.ssaoIntensity = i; prL.ssaoDirect = dd; }
            var variants = new (string n, System.Action on, System.Action off)[] {
                ("0now", () => SS(ssR, ssI, ssD), () => SS(ssR, ssI, ssD)),
                ("6brief", () => SS(0.75f, 1.35f, 0.42f), () => SS(ssR, ssI, ssD)),
                ("1nossao", () => SS(ssR, 0f, 0f), () => SS(ssR, ssI, ssD)),
                ("2ssao35_90", () => SS(0.35f, 0.9f, 0.1f), () => SS(ssR, ssI, ssD)),
                ("5nopost", () => { SS(0.35f, 0.9f, 0.1f); foreach (var c in Camera.allCameras) UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(c).renderPostProcessing = false; }, () => { SS(ssR, ssI, ssD); foreach (var c in Camera.allCameras) UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(c).renderPostProcessing = true; }) };
            var sv = -sunL2.transform.forward; float sunYawL = Mathf.Atan2(sv.x, sv.z) * Mathf.Rad2Deg;
            IEnumerator Views(string view)
            {
                // what stands where in this picture (a grid of rays: name and material, each once)
                var mcL = Camera.main; var what = new System.Text.StringBuilder();
                for (int gy = 1; gy < 16; gy++) for (int gx = 1; gx < 28; gx++)
                {
                    if (!Physics.Raycast(mcL.ViewportPointToRay(new Vector3(gx / 28f, gy / 16f, 0f)), out var hw, 400f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    var rw = hw.collider.GetComponentInChildren<MeshRenderer>(); if (!rw) rw = hw.collider.GetComponentInParent<MeshRenderer>(); string nm = rw ? rw.name + " [" + (rw.sharedMaterial ? rw.sharedMaterial.name : "-") + "]" : hw.collider.name;
                    if (namesSeen.Add(view + nm)) what.Append($"({gx / 28f:F2},{1f - gy / 16f:F2}) {nm}; ");
                }
                log.WriteLine($"[what] {view}: {what}");
                foreach (var (n, on, off) in variants)
                {
                    if (!prL || (fastL && n != "0now")) break;
                    on(); yield return new WaitForSeconds(0.7f); yield return Shot($"look_{view}_{n}.png"); yield return null; off();
                }
                yield return new WaitForSeconds(0.7f);
            }
            // the man, over the shoulder, the sun from his side
            gunL.SetView(false); cam.yaw = sunYawL + 110f; cam.pitch = 4f; yield return new WaitForSeconds(1.5f); yield return Views("man");
            // an enemy, face on, three metres off
            gunL.SetView(true); yield return new WaitForSeconds(0.6f);
            if (keepE)
            {
                cam.yaw = sunYawL + 130f; cam.pitch = 4f; yield return new WaitForSeconds(1f);
                var fwE = Vector3.ProjectOnPlane(Camera.main.transform.forward, Vector3.up).normalized;
                keepE.transform.position = player.transform.position + fwE * 2.6f - Camera.main.transform.right * 0.35f; keepE.transform.rotation = Quaternion.LookRotation(-fwE);
                yield return new WaitForSeconds(0.8f); yield return Views("enemy"); keepE.gameObject.SetActive(false);
            }
            // the street from the corniche
            cam.yaw = sunYawL + 180f; cam.pitch = 2f; yield return new WaitForSeconds(1f); yield return Views("street");
            // cars and the shopfronts behind them
            // (the owner's ten cars: one of each kind, the nearest; and a count of anything else standing in a parking place)
            var carsRoot = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(t => t.name == "Cars" && t.childCount > 5);
            var packs = carsRoot ? carsRoot.Cast<Transform>().Where(t => t.gameObject.activeInHierarchy && t.name.StartsWith("pack ")).ToList() : new System.Collections.Generic.List<Transform>();
            log.WriteLine($"[look] parked: {packs.Count()} of the owner's cars ({string.Join(", ", packs.GroupBy(t => t.name.Split(' ')[1]).Select(g => $"{g.Key} {g.Count()}"))}); others: {(carsRoot ? string.Join(", ", carsRoot.Cast<Transform>().Where(t => t.gameObject.activeInHierarchy && !t.name.StartsWith("pack ")).Select(t => t.name).Take(8)) : "-")}; {CityCars.Saloons} saloons");
            foreach (var mk in packs.Where(t => CityCars.InPlay(t.position)).GroupBy(t => t.name.Split(' ')[1]).Select(g => g.OrderBy(t => (t.position - home).sqrMagnitude).First()).ToList())
            {
                string s = "_" + mk.name.Split(' ')[1];
                var look = mk.position + Vector3.up * 0.9f; bool stood = false;
                for (int k = 0; k < 12 && !stood; k++)
                {
                    var dir = Quaternion.Euler(0f, sunYawL + 40f + k * 30f, 0f) * Vector3.forward; var from = look + dir * 5.2f;      // (the sun's side first)
                    if (!Physics.Raycast(new Vector3(from.x, look.y + 1.2f, from.z), Vector3.down, out var g, 4f) || g.point.y > look.y - 0.5f) continue;
                    var eye = g.point + Vector3.up * 1.65f; if (Physics.CheckSphere(g.point + Vector3.up * 1f, 0.45f)) continue;
                    if (Physics.Raycast(eye, (look - eye).normalized, out var b, 5.5f) && b.distance < 2.6f) continue;
                    Go(g.point + Vector3.up * 0.1f); stood = true;
                }
                if (!stood) { log.WriteLine($"[look] no clear spot by car {s}"); continue; }
                yield return new WaitForSeconds(0.4f); LookAt(look); yield return new WaitForSeconds(1f); LookAt(look); yield return new WaitForSeconds(0.6f);
                yield return Views("car" + s);
            }
            Go(home); log.WriteLine("done"); log.Close();
            Application.Quit(); yield break;
        }
        if (System.Environment.CommandLine.Contains("-bandprobe"))
        {
            // (graphics roadmap, 16 Dec 2026) what the cream band behind the city at night is, and the white heap in the afternoon:
            // the renderers along a few rays through them (nearest first), then the night view with one kind of thing off at a time
            foreach (var en in EnemyAI.All.ToArray()) if (en) Destroy(en.gameObject);
            var spB = FindFirstObjectByType<EnemySpawner>(); if (spB) spB.enabled = false;
            var lhB = FindLighthouseInScene(); var eyeB = player.transform.position; var mcB = Camera.main;
            void Rays(string what, Vector2[] at)
            {
                var rs = FindObjectsByType<Renderer>(FindObjectsSortMode.None);
                foreach (var a in at)
                {
                    var ray = mcB.ViewportPointToRay(new Vector3(a.x, 1f - a.y, 0f));
                    var hits = new System.Collections.Generic.List<(float d, Renderer r)>();
                    foreach (var r in rs) if (r && r.enabled && r.gameObject.activeInHierarchy && r.bounds.IntersectRay(ray, out float dd)) hits.Add((dd, r));
                    log.WriteLine($"[band] {what} ray at {a.x:F2},{a.y:F2} (from the top left): {hits.Count} renderers");
                    foreach (var (dd, r) in hits.OrderBy(h => h.d).Take(45))
                    {
                        var m = r.sharedMaterial; string path = r.transform.parent ? r.transform.parent.name + "/" + r.name : r.name;
                        log.WriteLine($"[band]   {dd,7:F1} m  {r.GetType().Name,-22} {path}  mat {(m ? m.name : "-")}  shader {(m && m.shader ? m.shader.name : "-")}  queue {(m ? m.renderQueue : 0)}  size {r.bounds.size:F0}");
                    }
                }
            }
            // the white heap: the afternoon, the sun behind
            TimeOfDay.Set(2, true); if (TimeOfDaySystem.Active) TimeOfDaySystem.Instance.hours = 16.5f; yield return new WaitForSeconds(2.5f);
            var tsB = -RenderSettings.sun.transform.forward; float sunYawB = Mathf.Atan2(tsB.x, tsB.z) * Mathf.Rad2Deg;
            cam.yaw = sunYawB + 180f; cam.pitch = 2f; yield return new WaitForSeconds(1.2f);
            yield return Shot("band_heap.png");
            Rays("heap", new[] { new Vector2(0.04f, 0.46f), new Vector2(0.09f, 0.47f), new Vector2(0.14f, 0.46f), new Vector2(0.18f, 0.48f) });
            {
                // which group the heap belongs to: the palace, the rest of the web city, the war detail - each off in turn
                var n1152 = GameObject.Find("Node-1152"); var r1152 = n1152 ? n1152.GetComponent<Renderer>() : null;
                if (r1152 && r1152.sharedMaterial) { var hm = r1152.sharedMaterial; log.WriteLine($"[band] Node-1152 {r1152.bounds.center:F1} size {r1152.bounds.size:F1}, material '{hm.name}' {hm.shader.name}: " + string.Join(", ", new[] { "baseColorFactor", "_BaseColor", "_Color" }.Where(hm.HasProperty).Select(q => $"{q} {hm.GetColor(q)}"))); }
                var city = GameObject.Find("Benghazi Corniche"); var palaceT = city ? city.transform.Find("palace") : null;
                var groups = new (string, Renderer[])[] {
                    ("palace", palaceT ? palaceT.GetComponentsInChildren<Renderer>() : new Renderer[0]),
                    ("city", city ? city.GetComponentsInChildren<Renderer>().Where(r => !palaceT || !r.transform.IsChildOf(palaceT)).ToArray() : new Renderer[0]),
                    ("detail", GameObject.Find("City Detail") ? GameObject.Find("City Detail").GetComponentsInChildren<Renderer>() : new Renderer[0]),
                    ("cut", GameObject.Find("Cut pieces") ? GameObject.Find("Cut pieces").GetComponentsInChildren<Renderer>() : new Renderer[0]) };
                foreach (var (gn, grs) in groups)
                {
                    var on = grs.Where(r => r && r.enabled).ToList(); foreach (var r in on) r.enabled = false;
                    yield return new WaitForSeconds(0.3f); yield return Shot($"band_heap_no{gn}.png"); log.WriteLine($"[band] heap with {gn} off ({on.Count} renderers)");
                    foreach (var r in on) if (r) r.enabled = true;
                }
            }
            // the night, toward the lighthouse
            TimeOfDay.Set(4, true); if (TimeOfDaySystem.Active) TimeOfDaySystem.Instance.hours = 0.17f; yield return new WaitForSeconds(2.5f);
            var toLB = lhB - eyeB; cam.yaw = Mathf.Atan2(toLB.x, toLB.z) * Mathf.Rad2Deg; cam.pitch = 1f; yield return new WaitForSeconds(1.2f);
            yield return Shot("band_0_base.png");
            Rays("night band", new[] { new Vector2(0.25f, 0.43f), new Vector2(0.32f, 0.44f), new Vector2(0.40f, 0.43f) });
            var allR = FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            var parts = allR.Where(r => r is ParticleSystemRenderer && r.enabled).ToList();
            foreach (var r in parts) r.enabled = false; yield return new WaitForSeconds(0.5f); yield return Shot("band_1_noparticles.png");
            foreach (var r in parts) if (r) r.enabled = true;
            var trans = allR.Where(r => r && !(r is ParticleSystemRenderer) && r.enabled && r.sharedMaterial && r.sharedMaterial.renderQueue > 2500).ToList();
            log.WriteLine($"[band] {parts.Count} particle renderers, {trans.Count} other transparent renderers: " + string.Join(", ", trans.GroupBy(r => r.sharedMaterial.name).OrderByDescending(g => g.Count()).Take(25).Select(g => $"{g.Key} x{g.Count()}")));
            foreach (var r in trans) r.enabled = false; yield return new WaitForSeconds(0.5f); yield return Shot("band_2_notransparent.png");
            foreach (var r in trans) if (r) r.enabled = true;
            var lamps = FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => l.enabled && l.type != LightType.Directional).ToList();
            foreach (var l in lamps) l.enabled = false; yield return new WaitForSeconds(0.5f); yield return Shot("band_3_nolamps.png");
            foreach (var l in lamps) if (l) l.enabled = true;
            var emis = allR.Where(r => r && r.enabled && r.sharedMaterial && r.sharedMaterial.IsKeywordEnabled("_EMISSION")).ToList();
            log.WriteLine($"[band] {lamps.Count} lamps, {emis.Count} emissive renderers");
            foreach (var r in emis) r.enabled = false; yield return new WaitForSeconds(0.5f); yield return Shot("band_4_noemissive.png");
            foreach (var r in emis) if (r) r.enabled = true;
            if (RenderSettings.skybox) { var sk = RenderSettings.skybox; RenderSettings.skybox = null; yield return new WaitForSeconds(0.5f); yield return Shot("band_5_nosky.png"); RenderSettings.skybox = sk; }
            log.WriteLine("done"); log.Close();
            Application.Quit(); yield break;
        }
        if (System.Environment.CommandLine.Contains("-probeshots"))
        {
            // (cinematic plan, stage 2) the pilot street of the bounced light, with its probes and without them from the same eye in
            // the same run: two views and two grey cards (one under cover, one in the open) at each time, the GPU's time and the
            // memory, and the whole day swept for a jump
            foreach (var en in EnemyAI.All.ToArray()) if (en) Destroy(en.gameObject);
            var spP = FindFirstObjectByType<EnemySpawner>(); if (spP) spP.enabled = false; player.enabled = false;
            var inv = System.Globalization.CultureInfo.InvariantCulture; var at = new System.Collections.Generic.List<Vector3>();
            foreach (var q in Resources.Load<TextAsset>("Lighting/probe_pilot").text.Trim().Split('|')) { var c = q.Split(','); at.Add(new Vector3(float.Parse(c[0], inv), float.Parse(c[1], inv), float.Parse(c[2], inv))); }
            var ccP = player.GetComponent<CharacterController>(); ccP.enabled = false; var mcP = Camera.main;
            var data = FindObjectsByType<UnityEngine.Rendering.ProbeVolumePerSceneData>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var prv = UnityEngine.Rendering.ProbeReferenceVolume.instance;
            log.WriteLine($"[probes] system on {prv.isInitialized}, scene data {data.Length}, pipeline '{UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline.name}', graphics memory {UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver() / 1048576f:F0} MiB");
            IEnumerator Probes(bool on) { foreach (var d in data) d.enabled = on; yield return new WaitForSeconds(1f); }
            IEnumerator Stand(Vector3 from, Vector3 to)
            {
                player.transform.position = from + Vector3.up * 0.1f; var d = to - from; cam.yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; cam.pitch = 1f; yield return new WaitForSeconds(1.2f);
            }
            Texture2D shot = null;
            IEnumerator Take(string file, int w, int h)
            {
                var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32); mcP.targetTexture = rt; for (int i = 0; i < 12; i++) yield return null;
                yield return new WaitForEndOfFrame(); var was = RenderTexture.active; RenderTexture.active = rt; if (shot) Destroy(shot); shot = new Texture2D(w, h, TextureFormat.RGB24, false); shot.ReadPixels(new Rect(0, 0, w, h), 0, 0); shot.Apply(); RenderTexture.active = was;
                mcP.targetTexture = null; rt.Release(); Destroy(rt); if (file != null) File.WriteAllBytes(Path.Combine(outDir, file), shot.EncodeToPNG());
            }
            string Stats() { var px = shot.GetPixels32(); var h = new int[256]; foreach (var c in px) h[(int)(0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b)]++; int n = 0, med = 0, low = 0; for (int i = 0; i < 256; i++) { if (i < 13) low += h[i]; n += h[i]; if (n * 2 <= px.Length) med = i; } return $"median {med}, crushed (<13) {100f * low / px.Length:F2} %"; }
            var card = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(card.GetComponent<Collider>()); var cardM = new Material(Shader.Find("Universal Render Pipeline/Lit")); cardM.SetColor("_BaseColor", new Color(0.5f, 0.5f, 0.5f)); cardM.SetFloat("_Smoothness", 0f); card.GetComponent<Renderer>().sharedMaterial = cardM; card.transform.localScale = Vector3.one * 0.5f; var card2 = Instantiate(card);
            foreach (var oc in UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(mcP).cameraStack) if (oc) oc.enabled = false;      // (the gun out of the picture: its black parts counted as crushed street)
            foreach (var (pi, hr, tn) in new[] { (0, 6.25f, "dawn"), (1, 12.5f, "noon"), (2, 16.5f, "afternoon"), (3, 18.75f, "sunset"), (4, 0.17f, "night") })
            {
                TimeOfDay.Set(pi, true); if (TimeOfDaySystem.Active) TimeOfDaySystem.Instance.hours = hr; yield return new WaitForSeconds(2.5f);
                foreach (var on in new[] { true, false })
                {
                    yield return Probes(on); string sfx = on ? "on" : "off"; card.SetActive(false);
                    for (int v = 0; v < 2; v++) { yield return Stand(at[v], at[1 - v]); yield return Take($"probe_{tn}_{(v == 0 ? "a" : "b")}_{sfx}.png", 1920, 1080); log.WriteLine($"[probes] {tn} view {v} {sfx}: {Stats()}"); }
                    // two cards in one picture, so one exposure: in the shop front and beside it, the face toward the eye, on the side the sun is not
                    card.SetActive(true); card2.SetActive(true); var lum = new float[2]; var sunD = -RenderSettings.sun.transform.forward; var mid = (at[2] + at[3]) * 0.5f; var across = Vector3.Cross(Vector3.up, (at[3] - at[2]).normalized);
                    if (Vector3.Dot(across, sunD) > 0f) across = -across;
                    var eyeAt = mid + across * 3.2f; if (Physics.Linecast(mid + Vector3.up * 1.2f, eyeAt + Vector3.up * 1.2f)) eyeAt = mid - across * 3.2f;
                    var face = (eyeAt - mid).normalized; yield return Stand(eyeAt, mid);
                    var cs = new[] { card.transform, card2.transform }; for (int k = 0; k < 2; k++) cs[k].SetPositionAndRotation(at[2 + k] + Vector3.up * 1.1f, Quaternion.LookRotation(face));
                    yield return Take($"probe_{tn}_cards_{sfx}.png", 1920, 1080);
                    for (int k = 0; k < 2; k++)
                    {
                        var sp = mcP.WorldToViewportPoint(cs[k].position + face * 0.25f); Color acc = Color.clear; int nn = 0;
                        for (int dx = -8; dx <= 8; dx++) for (int dy = -8; dy <= 8; dy++) { int px = (int)(sp.x * 1920f) + dx, py = (int)(sp.y * 1080f) + dy; if (px >= 0 && py >= 0 && px < 1920 && py < 1080) { acc += shot.GetPixel(px, py); nn++; } }
                        if (nn > 0) { acc /= nn; lum[k] = Mathf.Pow(Mathf.Max(0.2126f * acc.r + 0.7152f * acc.g + 0.0722f * acc.b, 1e-3f), 2.2f); log.WriteLine($"[probes] {tn} card {(k == 0 ? "in the shop front" : "beside it")} {sfx}: #{ColorUtility.ToHtmlStringRGB(acc)}, N.L {Vector3.Dot(face, sunD):F2}"); }
                    }
                    log.WriteLine($"[probes] {tn} {sfx}: in the shop front {Mathf.Log(Mathf.Max(lum[1], 1e-5f) / Mathf.Max(lum[0], 1e-5f), 2f):F2} stops darker than beside it"); card2.SetActive(false);
                }
            }
            card.SetActive(false); TimeOfDay.Set(1, true); if (TimeOfDaySystem.Active) TimeOfDaySystem.Instance.hours = 12.5f; yield return Stand(at[0], at[1]); int vs = QualitySettings.vSyncCount, fr = Application.targetFrameRate; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            for (int rep = 0; rep < 3; rep++) foreach (var on in new[] { true, false })
            {
                yield return Probes(on); var ft = new FrameTiming[1]; var g = new System.Collections.Generic.List<double>();
                for (float t0 = Time.unscaledTime; Time.unscaledTime - t0 < 5f;) { FrameTimingManager.CaptureFrameTimings(); yield return null; if (FrameTimingManager.GetLatestTimings(1, ft) > 0 && ft[0].gpuFrameTime > 0) g.Add(ft[0].gpuFrameTime); }
                g.Sort(); log.WriteLine($"[probes] gpu {(on ? "on" : "off")}: median {(g.Count > 0 ? g[g.Count / 2] : 0):F2} ms of {g.Count} frames at {Screen.width}x{Screen.height}, graphics memory {UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver() / 1048576f:F0} MiB");
            }
            QualitySettings.vSyncCount = vs; Application.targetFrameRate = fr;
            foreach (var on in new[] { true, false })
            {
                // the day in 5-minute steps: the mean brightness of 16 x 9 patches, the largest step between two neighbours in time
                yield return Probes(on); float[] last = null; float worst = 0f, worstAt = 0f, second = 0f;
                for (int i = 0; i <= 288; i++)
                {
                    if (TimeOfDaySystem.Active) TimeOfDaySystem.Instance.hours = i * 24f / 288f % 24f; for (int w = 0; w < 4; w++) yield return null;
                    yield return Take(null, 320, 180); var px = shot.GetPixels32(); var m = new float[144]; for (int q = 0; q < px.Length; q++) { int x = q % 320 / 20, y = q / 320 / 20; m[y * 16 + x] += (0.2126f * px[q].r + 0.7152f * px[q].g + 0.0722f * px[q].b) / 400f; }
                    if (last != null && i > 1) { float st = 0f; for (int q = 0; q < 144; q++) st += Mathf.Abs(m[q] - last[q]) / 144f; if (st > worst) { second = worst; worst = st; worstAt = i * 24f / 288f; } else if (st > second) second = st; }
                    last = m;
                }
                log.WriteLine($"[probes] day sweep {(on ? "on" : "off")}: largest step {worst:F2} of 255 at {worstAt:F2} h, the next {second:F2}");
            }
            log.WriteLine("done"); log.Close(); Application.Quit(); yield break;
        }
        if (System.Environment.CommandLine.Contains("-refshot"))
        {
            // (cinematic plan, stage 0) the owner's two pictures' view, the same every run: the PKM in hand, toward the lighthouse
            // with the city behind, at 12:30, 16:30 and 18:45, drawn at a true 2560x1440 (not the window enlarged). Twice each, to
            // show what two runs differ by; then a dark man-sized post at 150 m, to show a man is still seen through the haze
            foreach (var en in EnemyAI.All.ToArray()) if (en) Destroy(en.gameObject);
            var spR = FindFirstObjectByType<EnemySpawner>(); if (spR) spR.enabled = false;
            var gunR = player.GetComponent<WeaponController>(); int mgWas = HeroRoster.MachineGun;
            HeroRoster.MachineGun = 0; gunR.ApplyLoadout(); yield return null; gunR.switchTo = 3; yield return new WaitForSeconds(2.5f);
            var lhR = FindLighthouseInScene(); var eyeR = player.transform.position; var mcR = Camera.main;
            float yawR = Mathf.Atan2(lhR.x - eyeR.x, lhR.z - eyeR.z) * Mathf.Rad2Deg; cam.yaw = yawR + 12f; cam.pitch = 2f; yield return new WaitForSeconds(1f);
            log.WriteLine($"[ref] eye {mcR.transform.position:F2}, lighthouse {Vector3.Distance(eyeR, lhR):F0} m away at yaw {yawR:F0}, held {gunR.current}");
            IEnumerator Grab(string file)
            {
                var rt = new RenderTexture(2560, 1440, 24, RenderTextureFormat.ARGB32) { name = "reference shot" }; mcR.targetTexture = rt;
                for (int i = 0; i < 12; i++) yield return null;
                yield return new WaitForEndOfFrame();
                var was = RenderTexture.active; RenderTexture.active = rt; var tx = new Texture2D(2560, 1440, TextureFormat.RGB24, false); tx.ReadPixels(new Rect(0, 0, 2560, 1440), 0, 0); tx.Apply(); RenderTexture.active = was;
                mcR.targetTexture = null; File.WriteAllBytes(Path.Combine(outDir, file), tx.EncodeToPNG()); Destroy(tx); rt.Release(); Destroy(rt);
            }
            GameObject post = null; Vector3 postAt = Vector3.zero;
            for (int k = 0; k < 40 && !post; k++)
            {
                var d = Quaternion.Euler(0, cam.yaw - 25f + k * 1.25f, 0) * Vector3.forward; var at = mcR.transform.position + d * 150f;
                if (!Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out var g, 6f)) continue;
                if (Physics.Linecast(mcR.transform.position + d * 2f, g.point + Vector3.up * 1.2f)) continue;
                postAt = g.point + Vector3.up * 0.9f; post = GameObject.CreatePrimitive(PrimitiveType.Capsule); Destroy(post.GetComponent<Collider>());
                post.transform.position = postAt; post.transform.localScale = new Vector3(0.5f, 0.9f, 0.5f); var pm = new Material(Shader.Find("Universal Render Pipeline/Lit")); pm.SetColor("_BaseColor", new Color(0.3f, 0.29f, 0.25f)); pm.SetFloat("_Smoothness", 0.1f); post.GetComponent<Renderer>().sharedMaterial = pm; post.SetActive(false);
            }
            foreach (var (pi, hr, tn) in new[] { (1, 12.5f, "noon"), (2, 16.5f, "afternoon"), (3, 18.75f, "sunset") })
            {
                TimeOfDay.Set(pi, true); if (TimeOfDaySystem.Active) TimeOfDaySystem.Instance.hours = hr; yield return new WaitForSeconds(2.5f);
                yield return Grab($"ref_{tn}.png"); yield return Grab($"ref_{tn}_b.png");
                if (post) { post.SetActive(true); yield return Grab($"ref_{tn}_post.png"); post.SetActive(false); }
                var vp = mcR.WorldToViewportPoint(postAt);
                log.WriteLine($"[ref] {tn}: sun yaw {RenderSettings.sun.transform.eulerAngles.y + 180f:F0}; post at 150 m {(post ? $"px {vp.x * 2560f:F0} {(1f - vp.y) * 1440f:F0}" : "no clear line")}; {TimeOfDaySystem.Instance?.Line()}; {CinematicVolumeController.Instance?.Line()}");
            }
            HeroRoster.MachineGun = mgWas; log.WriteLine("done"); log.Close(); Application.Quit(); yield break;
        }
        if (System.Environment.CommandLine.Contains("-todshots"))
        {
            // (owner's lighting brief of the four times, 15 Dec 2026) the four times at the brief's clock and the night for the
            // regression, each from three views - first person into the sun, first person with the sun behind, and the corniche
            // toward the lighthouse - captured at 2x and 3x the window (1280x720: 2560x1440 and 3840x2160); then the frame time
            // of each quality tier at the window's own size
            foreach (var en in EnemyAI.All.ToArray()) if (en) Destroy(en.gameObject);
            var sp1 = FindFirstObjectByType<EnemySpawner>(); if (sp1) sp1.enabled = false;
            var lh = FindLighthouseInScene(); var eye0 = player.transform.position;
            log.WriteLine($"todshots: window {Screen.width}x{Screen.height}, {SystemInfo.graphicsDeviceName}, lighthouse at {lh:F0}");
            var times = new[] { (0, 6.25f, "dawn"), (1, 12.5f, "noon"), (2, 16.5f, "afternoon"), (3, 18.75f, "sunset"), (4, 0.17f, "night") };
            foreach (var (pi, hr, tn) in times)
            {
                TimeOfDay.Set(pi, true); if (TimeOfDaySystem.Active) TimeOfDaySystem.Instance.hours = hr;
                yield return new WaitForSeconds(2.5f);      // (the exposure settles in 0.4-0.8 s)
                var ts = -RenderSettings.sun.transform.forward; float sunYaw = Mathf.Atan2(ts.x, ts.z) * Mathf.Rad2Deg;
                var toL = lh - eye0; float lhYaw = Mathf.Atan2(toL.x, toL.z) * Mathf.Rad2Deg;
                log.WriteLine($"{tn}: clock {(TimeOfDaySystem.Active ? TimeOfDaySystem.Clock(TimeOfDaySystem.Instance.hours) : "?")}, sun elevation {Mathf.Asin(ts.y) * Mathf.Rad2Deg:F1}, azimuth {(sunYaw + 360f) % 360f:F0} (0 = +z), colour {RenderSettings.sun.color}, intensity {RenderSettings.sun.intensity:F2}");
                {
                    // the light's own sun/shade ratio (before the tone curve): the ground and a wall turned to the sun, lit by the sun
                    // and the ambient, against the same in shade (the ambient alone) - gamma-space units, as the shader adds them
                    float Lum(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
                    float sunL = Lum(RenderSettings.sun.color) * RenderSettings.sun.intensity, el = Mathf.Asin(Mathf.Clamp01(ts.y));
                    float up = Lum(RenderSettings.ambientSkyColor), side = Lum(RenderSettings.ambientEquatorColor);
                    log.WriteLine($"{tn}: ambient sky {up:F3} equator {side:F3} ground {Lum(RenderSettings.ambientGroundColor):F3} ({RenderSettings.ambientMode}); sun/shade stops on the ground {Mathf.Log((sunL * Mathf.Sin(el) + up) / Mathf.Max(up, 1e-4f), 2f):F2}, on a wall facing the sun {Mathf.Log((sunL * Mathf.Cos(el) + side) / Mathf.Max(side, 1e-4f), 2f):F2}");
                }
                {
                    // the grey card: a cube of 50 % grey (matte), one face square to the sun's azimuth and one at 90 degrees to it (no
                    // sun on it: the ambient alone, as in shade), read off the finished frame - the brief's sun/shade "after the tone curve"
                    var mc = Camera.main; cam.yaw = sunYaw + 225f; cam.pitch = 4f; yield return new WaitForSeconds(1.2f);      // (the rig turns over a few frames: the card is placed once it has)
                    var fw = Vector3.ProjectOnPlane(mc.transform.forward, Vector3.up).normalized;
                    var card = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(card.GetComponent<Collider>());
                    var cm = new Material(Shader.Find("Universal Render Pipeline/Lit")); cm.SetColor("_BaseColor", new Color(0.5f, 0.5f, 0.5f)); cm.SetFloat("_Smoothness", 0f); cm.SetFloat("_Metallic", 0f);
                    card.GetComponent<Renderer>().sharedMaterial = cm; card.transform.localScale = Vector3.one * 0.7f;
                    card.transform.position = mc.transform.position + fw * 3.2f - mc.transform.right * 0.5f - Vector3.up * 0.75f; card.transform.rotation = Quaternion.Euler(0f, sunYaw, 0f);      // (its top below the eye: the top face is the ground in the sun; one side square to the sun's azimuth, the next with no sun on it - picked by their normals)
                    var cardPos = card.transform.position; var cardRot = card.transform.rotation;
                    for (float tw = 0f; tw < 0.6f; tw += Time.unscaledDeltaTime) { card.transform.SetPositionAndRotation(cardPos, cardRot); yield return null; }      // (held: lower down, something in the street turned it)
                    card.transform.SetPositionAndRotation(cardPos, cardRot); yield return new WaitForEndOfFrame();
                    var grab = ScreenCapture.CaptureScreenshotAsTexture();
                    Color Patch(Vector3 w) { var sp = mc.WorldToScreenPoint(w); Color acc = Color.clear; int nn = 0; for (int dx = -4; dx <= 4; dx++) for (int dy = -4; dy <= 4; dy++) { int px = (int)sp.x + dx, py = (int)sp.y + dy; if (px < 0 || py < 0 || px >= grab.width || py >= grab.height) continue; acc += grab.GetPixel(px, py); nn++; } return nn > 0 ? acc / nn : Color.black; }
                    var ct = card.transform; var toCam = (mc.transform.position - ct.position).normalized; var sunD = -RenderSettings.sun.transform.forward;
                    Vector3 nSun = Vector3.zero, nShade = Vector3.zero, nTop = Vector3.zero; float bSun = -9f, bShade = 9f, bTop = -9f;
                    foreach (var n in new[] { ct.forward, -ct.forward, ct.right, -ct.right, ct.up, -ct.up })
                    {
                        if (Vector3.Dot(n, toCam) < 0.15f) continue;      // (the faces the camera sees)
                        float nl = Vector3.Dot(n, sunD), up = Vector3.Dot(n, Vector3.up);
                        if (up > bTop) { bTop = up; nTop = n; }
                        if (Mathf.Abs(up) < 0.5f && nl > bSun) { bSun = nl; nSun = n; }
                        if (Mathf.Abs(up) < 0.5f && Mathf.Abs(nl) < Mathf.Abs(bShade)) { bShade = nl; nShade = n; }
                    }
                    Color litC = Patch(ct.position + nSun * 0.36f), shC = Patch(ct.position + nShade * 0.36f), topC = Patch(ct.position + nTop * 0.36f);
                    float Lin(Color c) { float y = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b; return Mathf.Pow(Mathf.Max(y, 1e-4f), 2.2f); }
                    log.WriteLine($"{tn}: grey card after the tone curve (card yaw {ct.eulerAngles.y:F0}, sun yaw {sunYaw:F0}) - side face in the sun #{ColorUtility.ToHtmlStringRGB(litC)} (N.L {bSun:F2}), side face out of it #{ColorUtility.ToHtmlStringRGB(shC)} (N.L {bShade:F2}): {Mathf.Log(Lin(litC) / Lin(shC), 2f):F2} stops; top face #{ColorUtility.ToHtmlStringRGB(topC)} (N.L {Vector3.Dot(nTop, sunD):F2}): {Mathf.Log(Lin(topC) / Lin(shC), 2f):F2} stops over the shade face");
                    foreach (var li in FindObjectsByType<Light>(FindObjectsSortMode.None))
                        if (li.enabled && li.intensity > 0.001f && (li.type == LightType.Directional || (li.transform.position - cardPos).magnitude < li.range + 3f))
                            log.WriteLine($"{tn}: light '{li.name}' {li.type} {li.intensity:F3} #{ColorUtility.ToHtmlStringRGB(li.color)} range {li.range:F0} at {(li.transform.position - cardPos).magnitude:F1} m, mask {li.cullingMask:X}, shadows {li.shadows} {li.shadowStrength:F2}");
                    if (Physics.Raycast(cardPos - fw * 1.5f + Vector3.up * 0.5f, Vector3.down, out var gh, 5f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                    {
                        var gr = gh.collider.GetComponentInParent<Renderer>();
                        if (gr) foreach (var gm in gr.sharedMaterials) if (gm) log.WriteLine($"{tn}: ground '{gr.name}' material '{gm.name}' {gm.shader.name} colour {(gm.HasProperty("_BaseColor") ? gm.GetColor("_BaseColor").ToString() : "-")} smooth {(gm.HasProperty("_Smoothness") ? gm.GetFloat("_Smoothness") : -1f):F2} lightmap {gr.lightmapIndex} probes {gr.lightProbeUsage} {gr.reflectionProbeUsage}");
                        else log.WriteLine($"{tn}: ground '{gh.collider.name}' has no renderer of its own");
                    }
                    if (tn == "night" && System.Environment.CommandLine.Contains("-lightparts") && TimeOfDaySystem.Active)
                    {
                        // each light taken away in turn, the clock held still meanwhile: what the paving and the card's shade face lose
                        var sys = TimeOfDaySystem.Instance; var suns = FindObjectsByType<Light>(FindObjectsSortMode.None); var vols = FindObjectsByType<UnityEngine.Rendering.Volume>(FindObjectsSortMode.None);
                        var wasOn = new System.Collections.Generic.List<Light>(); foreach (var li in suns) if (li.enabled) wasOn.Add(li);
                        var shadeN = Vector3.zero; foreach (var n in new[] { ct.forward, -ct.forward, ct.right, -ct.right }) if (Vector3.Dot(n, toCam) > 0.15f && Vector3.Dot(n, sunD) < 0.1f) shadeN = n;
                        var monos = new System.Collections.Generic.List<Behaviour>(); foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)) if (mb.enabled && mb is TimeOfDay) monos.Add(mb);
                        sys.enabled = false; foreach (var mb in monos) mb.enabled = false;
                        var sh0 = RenderSettings.ambientProbe; float ri0 = RenderSettings.reflectionIntensity; var rt0 = RenderSettings.customReflectionTexture; float ai0 = RenderSettings.ambientIntensity;
                        IEnumerator Part(string what)
                        {
                            for (int w = 0; w < 4; w++) { ct.SetPositionAndRotation(cardPos, cardRot); yield return null; }
                            yield return new WaitForEndOfFrame(); Destroy(grab); grab = ScreenCapture.CaptureScreenshotAsTexture();
                            var g0 = cardPos + fw * 2.5f + mc.transform.right * 0.9f; g0.y = cardPos.y - 0.7f;
                            log.WriteLine($"{tn}: part {what}: card shade #{ColorUtility.ToHtmlStringRGB(Patch(cardPos + shadeN * 0.35f))}, paving #{ColorUtility.ToHtmlStringRGB(Patch(g0))}");
                        }
                        yield return Part("all");
                        foreach (var li in wasOn) if (li && li.type == LightType.Directional) { li.enabled = false; yield return Part("without " + li.name); li.enabled = true; }
                        foreach (var li in wasOn) if (li) li.enabled = false; yield return Part("without every light"); foreach (var li in wasOn) if (li) li.enabled = true;
                        RenderSettings.ambientProbe = new UnityEngine.Rendering.SphericalHarmonicsL2(); yield return Part("without the ambient"); RenderSettings.ambientProbe = sh0;
                        RenderSettings.ambientIntensity = 1f; yield return Part($"ambient intensity 1 (was {ai0:F2})"); RenderSettings.ambientIntensity = ai0;
                        RenderSettings.reflectionIntensity = 0f; yield return Part("without reflections"); RenderSettings.reflectionIntensity = ri0;
                        foreach (var v in vols) if (v && v.enabled) { v.enabled = false; yield return Part($"without volume '{v.name}' priority {v.priority}"); v.enabled = true; }
                        // what is left with the lights, the ambient and the reflections all out, and which object at the root brings it
                        foreach (var li in wasOn) if (li) li.enabled = false; RenderSettings.ambientProbe = new UnityEngine.Rendering.SphericalHarmonicsL2(); RenderSettings.reflectionIntensity = 0f;
                        yield return Part("everything out"); var c0 = Patch(cardPos + shadeN * 0.35f); string heavy = ""; var g00 = cardPos + fw * 2.5f + mc.transform.right * 0.9f; g00.y = cardPos.y - 0.7f; var p0 = Patch(g00);
                        Shader.SetGlobalFloat("_SmokeRimCut", 0f);
                        var sb = RenderSettings.skybox; RenderSettings.skybox = null; yield return Part("everything out, no sky material"); RenderSettings.skybox = sb;
                        RenderSettings.customReflectionTexture = null; yield return Part("everything out, no reflection cube"); RenderSettings.customReflectionTexture = rt0;
                        var roots = new System.Collections.Generic.List<GameObject>(); for (int si = 0; si < UnityEngine.SceneManagement.SceneManager.sceneCount; si++) roots.AddRange(UnityEngine.SceneManagement.SceneManager.GetSceneAt(si).GetRootGameObjects());
                        roots.AddRange(gameObject.scene.GetRootGameObjects());
                        foreach (var ro in roots)
                        {
                            if (!ro || !ro.activeSelf || ro == card || mc.transform.IsChildOf(ro.transform) || transform.IsChildOf(ro.transform)) continue;
                            ro.SetActive(false); for (int w = 0; w < 3; w++) { ct.SetPositionAndRotation(cardPos, cardRot); yield return null; }
                            yield return new WaitForEndOfFrame(); Destroy(grab); grab = ScreenCapture.CaptureScreenshotAsTexture(); var c1 = Patch(cardPos + shadeN * 0.35f); var g1 = cardPos + fw * 2.5f + mc.transform.right * 0.9f; g1.y = cardPos.y - 0.7f; var c2 = Patch(g1); ro.SetActive(true);
                            if (Mathf.Abs(c1.r - c0.r) + Mathf.Abs(c1.g - c0.g) + Mathf.Abs(c1.b - c0.b) + Mathf.Abs(c2.r - p0.r) + Mathf.Abs(c2.g - p0.g) > 0.05f) { heavy += $" '{ro.name}' #{ColorUtility.ToHtmlStringRGB(c1)}/#{ColorUtility.ToHtmlStringRGB(c2)}"; c0 = c1; p0 = c2; }      // (against the one before: what stays changed after its object is back is named once)
                        }
                        log.WriteLine($"{tn}: part roots that change the card ({roots.Count} tried):{(heavy == "" ? " none" : heavy)}");
                        foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                            if (r.isVisible && r.bounds.SqrDistance(cardPos + Vector3.down * 0.7f + fw * 2.5f) < 0.2f && r.gameObject != card) foreach (var gm in r.sharedMaterials) if (gm)
                                log.WriteLine($"{tn}: part near '{r.name}' '{gm.name}' {gm.shader.name} smooth {(gm.HasProperty("_Smoothness") ? gm.GetFloat("_Smoothness") : -1f):F2} metal {(gm.HasProperty("_Metallic") ? gm.GetFloat("_Metallic") : -1f):F2} colour {(gm.HasProperty("_BaseColor") ? ColorUtility.ToHtmlStringRGBA(gm.GetColor("_BaseColor")) : "-")} emission {(gm.IsKeywordEnabled("_EMISSION") ? gm.GetColor("_EmissionColor").ToString() : "off")} queue {gm.renderQueue}");
                        foreach (var li in wasOn) if (li) li.enabled = true; RenderSettings.ambientProbe = sh0; RenderSettings.reflectionIntensity = ri0;
                        sys.enabled = true; foreach (var mb in monos) mb.enabled = true;
                    }
                    log.WriteLine($"{tn}: reflections {RenderSettings.reflectionIntensity:F3} {RenderSettings.defaultReflectionMode}, eye {TimeOfDay.EyeStops:F2}, ambient {RenderSettings.ambientMode} intensity {RenderSettings.ambientIntensity:F2}");
                    yield return Shot($"tod_{tn}_card.png");
                    Destroy(grab); Destroy(card); Destroy(cm);
                }
                foreach (var (vn, yaw, pitch) in new[] { ("tosun", sunYaw, -Mathf.Clamp(Mathf.Asin(ts.y) * Mathf.Rad2Deg * 0.5f, 0f, 12f)), ("awaysun", sunYaw + 180f, 2f), ("lighthouse", lhYaw, 1f) })
                {
                    cam.yaw = yaw; cam.pitch = pitch; yield return new WaitForSeconds(1.0f);
                    foreach (int k in new[] { 2, 3 })
                    {
                        yield return new WaitForEndOfFrame();
                        ScreenCapture.CaptureScreenshot(Path.Combine(outDir, $"tod_{tn}_{vn}_{(k == 2 ? "2k" : "4k")}.png"), k);
                        yield return null; yield return null;
                    }
                }
            }
            // the frame time per quality tier (vsync off), the noon's start view, 200 frames each
            TimeOfDay.Set(1, true); if (TimeOfDaySystem.Active) TimeOfDaySystem.Instance.hours = 12.5f; cam.yaw = startYaw; cam.pitch = 2f;
            QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            for (int q = 0; q < 4; q++)
            {
                GraphicsQuality.Set(q, false, false); QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; yield return new WaitForSeconds(1.5f);      // (the menu puts its own frame cap back)
                float sum = 0; int fr = 0; while (fr < 200) { yield return null; sum += Time.unscaledDeltaTime; fr++; }
                log.WriteLine($"tier {q} ({GraphicsQuality.Name}): {sum / fr * 1000f:F2} ms a frame ({fr / sum:F0} fps) at {Screen.width}x{Screen.height}, render scale {UnityEngine.Rendering.Universal.UniversalRenderPipeline.asset.renderScale:F2}, upscaler {UnityEngine.Rendering.Universal.UniversalRenderPipeline.asset.upscalingFilter}, shadows {UnityEngine.Rendering.Universal.UniversalRenderPipeline.asset.shadowDistance:F0} m x{UnityEngine.Rendering.Universal.UniversalRenderPipeline.asset.shadowCascadeCount} @{UnityEngine.Rendering.Universal.UniversalRenderPipeline.asset.mainLightShadowmapResolution}");
            }
            log.WriteLine("done"); log.Close();
            Application.Quit(); yield break;
        }
        if (System.Environment.CommandLine.Contains("-timeshots"))
        {
            // the same two views at each time of day
            foreach (var en in EnemyAI.All.ToArray()) if (en) Destroy(en.gameObject);
            var sp0 = FindFirstObjectByType<EnemySpawner>(); if (sp0) sp0.enabled = false;
            for (int i = 0; i < TimeOfDay.Presets.Length; i++)
            {
                TimeOfDay.Set(i, true);
                cam.yaw = startYaw; cam.pitch = 2f; yield return new WaitForSeconds(1.2f);
                yield return Shot($"time_{i}_{TimeOfDay.Presets[i].name.ToLowerInvariant()}.png");
                cam.yaw = startYaw + 150f; yield return new WaitForSeconds(0.8f);
                yield return Shot($"time_{i}_{TimeOfDay.Presets[i].name.ToLowerInvariant()}_b.png");
                if (TimeOfDaySystem.Active)
                {
                    // (owner's lighting brief: the air toward the sun - the glow, the shafts between the buildings, the gun against the light)
                    var ts = -RenderSettings.sun.transform.forward; cam.yaw = Mathf.Atan2(ts.x, ts.z) * Mathf.Rad2Deg; cam.pitch = -Mathf.Clamp(Mathf.Asin(ts.y) * Mathf.Rad2Deg * 0.5f, 0f, 12f);
                    yield return new WaitForSeconds(0.8f);
                    yield return Shot($"time_{i}_{TimeOfDay.Presets[i].name.ToLowerInvariant()}_tosun.png");
                    cam.pitch = 2f;
                }
                if (i == 1 || i == 3)
                {
                    // the surface audit, at noon and at sunset: a building's face and corners close up, and a man in
                    // dark kit in the open, seen from the side away from the sun and from the lit side
                    string tn = TimeOfDay.Presets[i].name.ToLowerInvariant();
                    var eye = player.transform.position + Vector3.up * 1.2f; var mt = Camera.main.transform;
                    cam.yaw = startYaw; cam.pitch = 2f; yield return null;
                    var flat = Vector3.ProjectOnPlane(mt.forward, Vector3.up).normalized;
                    IEnumerator World(string f, Vector3 from, Vector3 at) => Inspect(f, mt.InverseTransformPoint(from), mt.InverseTransformPoint(at));
                    // (the balustrade close-up is the editor's SurfacePolish.Audit: from here the camera lands in the player)
                    // a building: the first tall face found turning from the view, beyond the promenade
                    bool built = false;
                    for (int a = 0; a <= 120 && !built; a += 10)
                        for (int sg = -1; sg <= 1 && !built; sg += 2)
                        {
                            var dir = Quaternion.Euler(0, a * sg, 0) * flat;
                            if (!Physics.Raycast(eye + Vector3.up * 3f, dir, out var bh, 150f, ~(1 << 2), QueryTriggerInteraction.Ignore) || bh.distance < 12f || bh.collider.bounds.size.y < 6f || Mathf.Abs(bh.normal.y) > 0.3f) continue;
                            var side = Vector3.Cross(Vector3.up, bh.normal).normalized;
                            yield return World($"audit_{tn}_building.png", bh.point + bh.normal * 5f + side * 3.5f - Vector3.up * 1.5f, bh.point + side * 0.5f);
                            log.WriteLine($"audit: building face {bh.distance:F0} m away ({bh.collider.name})"); built = true;
                        }
                    var wcA = FindFirstObjectByType<WeaponController>();
                    if (wcA)
                    {
                        wcA.SetView(false); yield return new WaitForSeconds(0.6f);
                        var toSun = -RenderSettings.sun.transform.forward; toSun.y = 0; toSun.Normalize();
                        var pt = player.transform;
                        // from the shaded side (the sun behind him) and from the lit side
                        yield return Inspect($"audit_{tn}_soldier_shade.png", mt.InverseTransformPoint(pt.position - toSun * 2.6f + Vector3.up * 1.5f), mt.InverseTransformPoint(pt.position + Vector3.up * 1.15f));
                        yield return Inspect($"audit_{tn}_soldier_lit.png", mt.InverseTransformPoint(pt.position + toSun * 2.6f + Vector3.up * 1.5f), mt.InverseTransformPoint(pt.position + Vector3.up * 1.15f));
                        wcA.SetView(true); yield return new WaitForSeconds(0.4f);
                    }
                }
                // the cost of the picture: frame time with no cap (vsync off), over 150 frames of each view
                int vs = QualitySettings.vSyncCount, tf = Application.targetFrameRate; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
                float ms = 0, worstMs = 0; int fr = 0;
                // (owner's lighting brief, 15 Dec 2026: the GPU's own time, the CPU's main thread, the draw calls and the graphics
                //  memory as well - FrameTimingManager and the release player's render and memory counters)
                double gpu = 0, cpu = 0; int gfr = 0; long draws = 0, batches = 0, setpass = 0; int rfr = 0; long gfxMem = 0;
                var recDraw = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Draw Calls Count");
                var recBatch = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Batches Count");
                var recPass = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "SetPass Calls Count");
                var recMem = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "Gfx Used Memory");
                var ft = new FrameTiming[1];
                for (int v = 0; v < 2; v++)
                {
                    cam.yaw = startYaw + 150f * v; yield return new WaitForSeconds(0.4f);
                    for (int k = 0; k < 150; k++)
                    {
                        yield return null; float d = Time.unscaledDeltaTime * 1000f; ms += d; worstMs = Mathf.Max(worstMs, d); fr++;
                        FrameTimingManager.CaptureFrameTimings();
                        if (FrameTimingManager.GetLatestTimings(1, ft) > 0 && ft[0].gpuFrameTime > 0) { gpu += ft[0].gpuFrameTime; cpu += ft[0].cpuMainThreadFrameTime; gfr++; }
                        if (recDraw.Valid && recDraw.LastValue > 0) { draws += recDraw.LastValue; batches += recBatch.LastValue; setpass += recPass.LastValue; rfr++; }
                        if (recMem.Valid) gfxMem = System.Math.Max(gfxMem, recMem.LastValue);
                    }
                }
                recDraw.Dispose(); recBatch.Dispose(); recPass.Dispose(); recMem.Dispose();
                QualitySettings.vSyncCount = vs; Application.targetFrameRate = tf;
                log.WriteLine($"cost {TimeOfDay.Name}: GPU {(gfr > 0 ? gpu / gfr : -1):F2} ms, CPU main {(gfr > 0 ? cpu / gfr : -1):F2} ms ({gfr} timed frames), draw calls {(rfr > 0 ? draws / rfr : -1)}, batches {(rfr > 0 ? batches / rfr : -1)}, set-pass {(rfr > 0 ? setpass / rfr : -1)}, gfx memory peak {gfxMem / 1048576} MB, quality {GraphicsQuality.Name} {Screen.width}x{Screen.height}");
                log.WriteLine($"time of day {TimeOfDay.Name} ({(TimeOfDay.OldLook ? "old look" : "depth pass")}): {ms / fr:F2} ms a frame uncapped ({1000f * fr / ms:F0} fps), worst {worstMs:F1} ms, fog {RenderSettings.fogDensity:F4}");
                log.WriteLine($"time of day {TimeOfDay.Name}: sun {RenderSettings.sun.intensity:F2} at {Vector3.Angle(-RenderSettings.sun.transform.forward, Vector3.ProjectOnPlane(-RenderSettings.sun.transform.forward, Vector3.up)):F0} deg up, sky light {RenderSettings.ambientIntensity:F2}, {1f / Time.smoothDeltaTime:F0} fps");
                log.WriteLine(TimeOfDay.Matrix());
                if (TimeOfDaySystem.Active) log.WriteLine($"tod lights: sun {RenderSettings.sun.intensity:F3} colour {RenderSettings.sun.color}, ambient sky {RenderSettings.ambientSkyColor} horizon {RenderSettings.ambientEquatorColor} ground {RenderSettings.ambientGroundColor}, fog pass {(!RenderSettings.fog)}");
                if (i == TimeOfDay.Night)
                {
                    // the first view through the night-vision tube, and what it costs
                    TimeOfDay.SetNvg(true); cam.yaw = startYaw; cam.pitch = 2f; yield return new WaitForSeconds(0.8f);
                    yield return Shot($"time_{i}_midnight_nvg.png");
                    QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
                    float nms = 0; int nfr = 0; for (int k = 0; k < 150; k++) { yield return null; nms += Time.unscaledDeltaTime * 1000f; nfr++; }
                    QualitySettings.vSyncCount = vs; Application.targetFrameRate = tf;
                    log.WriteLine($"nvg: {nms / nfr:F2} ms a frame uncapped (first view only), " + TimeOfDay.Matrix());
                    TimeOfDay.SetNvg(false);
                }
            }
            if (TimeOfDaySystem.Active)
            {
                // THE WHOLE DAY IN A MINUTE: the clock run round once, and the biggest step any value takes between two frames.
                // A discrete jump shows as one step many times the others; a smooth day has none.
                var sys = TimeOfDaySystem.Instance; float keepDay = sys.dayMinutes; sys.dayMinutes = 1f;
                cam.yaw = startYaw; cam.pitch = 2f; yield return null;
                var sun = RenderSettings.sun; Quaternion pr = sun.transform.rotation; float pi = sun.intensity, pev = sys.EvNow, pfog = sys.S.fogDensity; Color pc = sun.color;
                var stepPrev = new float[5]; var stepPrev2 = new float[5]; var spikes = new int[5]; var spikeAt = new[] { "", "", "", "", "" };
                float mAng = 0, mI = 0, mEv = 0, mCol = 0, mFog = 0; string aAt = "", iAt = "", eAt = "", cAt = "", fAt = ""; int sf = 0; float start = sys.hours, gone = 0;
                while (gone < 24f && sf < 40000)
                {
                    yield return null; sf++;
                    float step = Mathf.Repeat(sys.hours - start, 24f); if (step < gone - 12f) break;
                    float mins = Mathf.Max((step - gone) * 60f, 1e-3f); gone = Mathf.Max(gone, step);
                    // (rates per game minute: the clock moves ~9 game minutes a frame here, so a step is judged against the time it took)
                    // (the angle from the cross and the dot of the two directions: Quaternion.Angle's acos rounds steps under ~0.05 deg)
                    Vector3 f0 = pr * Vector3.forward, f1 = sun.transform.forward;
                    float ang = Mathf.Atan2(Vector3.Cross(f0, f1).magnitude, Vector3.Dot(f0, f1)) * Mathf.Rad2Deg / mins, di = Mathf.Abs(Mathf.Log(Mathf.Max(sun.intensity, 1e-5f) / Mathf.Max(pi, 1e-5f), 2f));
                    di /= mins; float dev = Mathf.Abs(sys.EvNow - pev) / mins, dc = 1f / mins * Mathf.Max(Mathf.Abs(sun.color.r - pc.r), Mathf.Max(Mathf.Abs(sun.color.g - pc.g), Mathf.Abs(sun.color.b - pc.b)));
                    float df = Mathf.Abs(Mathf.Log(Mathf.Max(sys.S.fogDensity, 1e-6f) / Mathf.Max(pfog, 1e-6f), 2f)) / mins;
                    string at = TimeOfDaySystem.Clock(sys.hours);
                    // a JUMP is one frame's step several times the steps either side of it (a smooth curve has none, however steep)
                    // (on the rates per game minute: a long frame moves everything further, and is not a jump)
                    float[] cur = { ang, di, dev, dc, df }; float[] floor = { 0.1f, 0.02f, 0.02f, 0.002f, 0.02f };
                    for (int q = 0; q < 5; q++) { if (sf > 2 && stepPrev[q] > floor[q] && stepPrev[q] > 4f * Mathf.Max(stepPrev2[q], cur[q])) { spikes[q]++; if (spikeAt[q] == "") spikeAt[q] = at; } stepPrev2[q] = stepPrev[q]; stepPrev[q] = cur[q]; }
                    if (ang > mAng) { mAng = ang; aAt = at; } if (di > mI) { mI = di; iAt = at; } if (dev > mEv) { mEv = dev; eAt = at; } if (dc > mCol) { mCol = dc; cAt = at; } if (df > mFog) { mFog = df; fAt = at; }
                    pr = sun.transform.rotation; pi = sun.intensity; pev = sys.EvNow; pc = sun.color; pfog = sys.S.fogDensity;
                    if (sf % 600 == 0) log.WriteLine("sweep " + sys.Line());
                }
                sys.dayMinutes = keepDay;
                float per = 24f * 60f / Mathf.Max(sf, 1);
                log.WriteLine($"day sweep: {sf} frames for {gone:F1} h ({per:F1} game minutes a frame); fastest change, per game minute: sun direction {mAng:F3} deg at {aAt}, sun strength {mI:F4} stops at {iAt}, " +
                              $"exposure {mEv:F4} EV at {eAt}, sun colour {mCol:F5} at {cAt}, fog {mFog:F4} stops at {fAt}; " +
                              $"jumps (one frame 4x its neighbours): direction {spikes[0]} {spikeAt[0]}, strength {spikes[1]} {spikeAt[1]}, exposure {spikes[2]} {spikeAt[2]}, colour {spikes[3]} {spikeAt[3]}, fog {spikes[4]} {spikeAt[4]} - " +
                              $"{(spikes[0] + spikes[1] + spikes[2] + spikes[3] + spikes[4] == 0 ? "PASS (continuous)" : "FAIL (a jump)")}");
            }
            log.WriteLine("done"); log.Close();
            Application.Quit(); yield break;
        }
        if (System.Environment.CommandLine.Contains("-moveshots"))
        {
            // the second set of moves, photographed from outside in third person (move_*.png)
            foreach (var en in EnemyAI.All.ToArray()) if (en) Destroy(en.gameObject);
            var spm = FindFirstObjectByType<EnemySpawner>(); if (spm) spm.enabled = false;
            var wm = player.GetComponent<WeaponController>(); if (wm) wm.SetView(false);
            cam.pitch = 8f; yield return new WaitForSeconds(0.8f);
            yield return Moves(wm);
            log.WriteLine("done"); log.Close();
            Application.Quit(); yield break;
        }
        if (System.Environment.CommandLine.Contains("-reloadfilm"))
        {
            // the rifle reloaded (key R) with rounds still in it, as the owner played it: every frame at 30 a second
            foreach (var en in EnemyAI.All.ToArray()) if (en) Destroy(en.gameObject);
            var spr = FindFirstObjectByType<EnemySpawner>(); if (spr) spr.enabled = false;
            var wr = player.GetComponent<WeaponController>(); if (wr) wr.SetView(true);
            player.moveInput = Vector2.zero; player.sprint = false; cam.pitch = 4f;
            yield return new WaitForSeconds(3.5f);
            var vmr = wr.View;
            if (System.Environment.CommandLine.Contains("-reloadempty")) wr.W.mag = 0;      // the magazine run dry: the handle is pulled too
            typeof(WeaponController).GetMethod("StartReload", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(wr, null);
            log.WriteLine($"reload started: {wr.ReloadDuration:F2} s, tactical {wr.LastReloadTactical}");
            Time.captureFramerate = 30;
            for (int f = 0; f < Mathf.CeilToInt(wr.ReloadDuration * 30) + 20; f++)
            {
                yield return new WaitForEndOfFrame();
                var shot = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(outDir, $"film_reload_{f:000}.png"), shot.EncodeToPNG()); Destroy(shot);
                if (f % 10 == 0) log.WriteLine($"reload frame {f}: {vmr.ReloadDebug()} | {vmr.InspectDebug()} | {vmr.TwistDebug()}");
                yield return null;
            }
            Time.captureFramerate = 0;
            log.WriteLine("reload film done"); log.Close();
            Application.Quit(); yield break;
        }
        if (System.Environment.CommandLine.Contains("-inspectonly"))
        {
            // the rifle looked over (key I), through his own eyes: every frame at 30 a second
            foreach (var en in EnemyAI.All.ToArray()) if (en) Destroy(en.gameObject);
            var spi = FindFirstObjectByType<EnemySpawner>(); if (spi) spi.enabled = false;
            var wi = player.GetComponent<WeaponController>(); if (wi) wi.SetView(true);
            player.moveInput = Vector2.zero; player.sprint = false; cam.pitch = 4f;
            yield return new WaitForSeconds(1.0f);
            log.WriteLine($"at the hip ready: {wi.View.TwistDebug()}");
            yield return Shot("film_ready_hip.png");                     // the rifle up at the ready, before he lets it down
            yield return new WaitForSeconds(2.5f);                       // long enough to drop to the low ready
            log.WriteLine($"at the ready: {wi.View.TwistDebug()}");
            yield return Shot("film_ready_arm.png");
            // on the sights (owner, Dec 2026: "in sniping something is off"): the support hand must stay under the sight line
            wi.aimHeld = true; yield return new WaitForSeconds(1.0f);
            log.WriteLine($"aiming: {wi.View.TwistDebug()}");
            yield return Shot("film_aim.png");
            wi.aimHeld = false; yield return new WaitForSeconds(0.8f);
            if (System.Environment.CommandLine.Contains("-readyonly")) { log.Close(); Application.Quit(); yield break; }
            var vmi = wi.View; vmi.Inspect(); log.WriteLine($"inspect started: {vmi.Inspecting}");
            Time.captureFramerate = 30;
            for (int f = 0; f < Mathf.CeilToInt(ViewModel.InspectTime * 30) + 15; f++)
            {
                yield return new WaitForEndOfFrame();
                var shot = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(outDir, $"film_inspect_{f:000}.png"), shot.EncodeToPNG()); Destroy(shot);
                if (f % 10 == 0 || (f >= 64 && f <= 76)) log.WriteLine($"inspect frame {f}: {vmi.ReloadDebug()} | {vmi.HandleDebug()} | {vmi.InspectDebug()} | {vmi.TwistDebug()}");
                yield return null;
            }
            Time.captureFramerate = 0;
            // and stopped half way by the trigger: back to the ready at once
            vmi.Inspect(); yield return new WaitForSeconds(1.4f); vmi.StopInspect(); yield return new WaitForSeconds(0.3f);
            yield return Shot("film_inspect_stopped.png");
            log.WriteLine("inspect done"); log.Close();
            Application.Quit(); yield break;
        }
        if (System.Environment.CommandLine.Contains("-filmonly"))
        {
            // just the film takes, on open ground in third person, facing the open side (away from the sea wall)
            foreach (var en in EnemyAI.All.ToArray()) if (en) Destroy(en.gameObject);
            var spf = FindFirstObjectByType<EnemySpawner>(); if (spf) spf.enabled = false;
            var wf = player.GetComponent<WeaponController>(); if (wf) wf.SetView(false);
            cam.pitch = 8f; yield return new WaitForSeconds(0.6f);
            // standing close-ups first: the boots from behind and in front, the arm from the side
            player.moveInput = Vector2.zero; yield return new WaitForSeconds(1.2f);
            yield return Film("stand_face", 12, new Vector3(-0.35f, 1.62f, 1.1f), new Vector3(0f, 1.58f, 0f));
            yield return Film("stand_full_front", 12, new Vector3(-0.6f, 1.1f, 3.2f), new Vector3(0f, 0.95f, 0f));
            yield return Film("stand_full_back", 12, new Vector3(0.6f, 1.2f, -3.2f), new Vector3(0f, 1.0f, 0f));
            yield return Film("stand_feet_back", 20, new Vector3(0.1f, 0.45f, -1.6f), new Vector3(0f, 0.3f, 0f));
            yield return Film("stand_feet_front", 20, new Vector3(-0.1f, 0.45f, 1.6f), new Vector3(0f, 0.3f, 0f));
            yield return Film("stand_arm_left", 20, new Vector3(-1.5f, 1.3f, 0.6f), new Vector3(0f, 1.15f, 0.25f));
            yield return Film("stand_arm_right", 20, new Vector3(1.5f, 1.3f, 0.6f), new Vector3(0f, 1.15f, 0.25f));
            yield return FilmTakes();
            // and through his own eyes: at the ready, then at a sprint
            if (wf) wf.SetView(true);
            player.moveInput = Vector2.zero; player.sprint = false; yield return new WaitForSeconds(1.0f);
            yield return Shot("film_fp_ready.png");
            yield return Open(Vector2.up, 2f, 7.6f);
            player.moveInput = Vector2.up; player.sprint = true; yield return new WaitForSeconds(1.0f);
            yield return Shot("film_fp_sprint.png");
            player.moveInput = Vector2.zero; player.sprint = false;
            log.WriteLine("film done"); log.Close();
            Application.Quit(); yield break;
        }
        if (System.Environment.CommandLine.Contains("-enemylook"))
        {
            // the enemy characters (EnemyLook): three men in front of you - standing, walking, crouched - photographed
            // from in front, then filmed walking (owner, Dec 2026: "one character for the enemies")
            foreach (var en in EnemyAI.All.ToArray()) if (en) Destroy(en.gameObject);
            var spl = FindFirstObjectByType<EnemySpawner>(); if (spl) spl.enabled = false;
            var wl = player.GetComponent<WeaponController>(); if (wl) wl.SetView(false);
            cam.pitch = 2f; yield return new WaitForSeconds(0.5f);
            log.WriteLine($"enemy look: {EnemyLook.Count} characters");
            var ct0 = Camera.main.transform; var fw = Vector3.ProjectOnPlane(ct0.forward, Vector3.up).normalized; var rt0 = Vector3.Cross(Vector3.up, fw);
            var men = new System.Collections.Generic.List<EnemyAI>();
            int menN = Mathf.Clamp(EnemyLook.Count, 3, 9);          // one of each character (they come in turn)
            float gap = menN > 5 ? 0.85f : 1.1f, first = menN > 3 ? -gap * (menN - 1) * 0.5f + 0.4f : 0.6f;
            for (int i = 0; i < menN; i++)
            {
                var at = player.transform.position + fw * (menN > 3 ? 5.6f : 4.2f) + rt0 * (first + i * gap);
                if (Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out var gh, 6f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) at = gh.point;
                var e = Instantiate(spl.enemyPrefab, at, Quaternion.LookRotation(-fw)).GetComponent<EnemyAI>(); men.Add(e);
            }
            yield return null; yield return null;
            for (int i = 0; i < men.Count; i++)
            {
                var e = men[i]; e.enabled = false; var an = e.GetComponentInChildren<Animator>();
                string rs = string.Join(", ", e.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.gameObject.activeInHierarchy).Select(r => $"{r.name}({(r as SkinnedMeshRenderer)?.sharedMesh?.name ?? r.GetType().Name})"));
                log.WriteLine($"enemy {i}: renderers on: {rs}");
                if (i % 3 == 1) an.SetFloat("VelZ", 1.9f); if (i % 3 == 2) an.SetBool("Crouch", true);
            }
            yield return new WaitForSeconds(1.5f);
            yield return Shot("enemy_look_front.png");
            yield return Inspect("enemy_look_close.png", new Vector3(0.9f, -0.15f, 2.6f), new Vector3(1.0f, -0.35f, 5.6f));
            Time.captureFramerate = 30;
            for (int f = 0; f < 60; f++) { yield return new WaitForEndOfFrame(); var shot = ScreenCapture.CaptureScreenshotAsTexture(); File.WriteAllBytes(Path.Combine(outDir, $"film_enemy_{f:000}.png"), shot.EncodeToPNG()); Destroy(shot); yield return null; }
            Time.captureFramerate = 0;
            foreach (var e in men) { var an = e.GetComponentInChildren<Animator>(); an.transform.root.rotation = Quaternion.LookRotation(rt0); }
            yield return new WaitForSeconds(0.3f); yield return Shot("enemy_look_side.png");
            log.WriteLine("done"); log.Close();
            Application.Quit(); yield break;
        }
        if (System.Environment.CommandLine.Contains("-strafefilm"))
        {
            // (owner, Dec 2026: "moving sideways and back does not feel good, only forward") third person, at a jog with
            // no sprint: forward, right, left, back, back-right - filmed (15 a second) and the body's turn logged
            foreach (var en in EnemyAI.All.ToArray()) if (en) Destroy(en.gameObject);
            var sps = FindFirstObjectByType<EnemySpawner>(); if (sps) sps.enabled = false;
            var ws = player.GetComponent<WeaponController>(); if (ws) ws.SetView(false);
            cam.pitch = 8f; yield return new WaitForSeconds(0.8f);
            var legs = new (string, Vector2)[] { ("forward", Vector2.up), ("right", Vector2.right), ("left", Vector2.left), ("back", Vector2.down), ("back right", new Vector2(0.7071f, -0.7071f)) };
            int fr = 0;
            foreach (var (nm, mv) in legs)
            {
                yield return Open(mv, 2.6f, 5f);
                player.moveInput = mv; Time.captureFramerate = 30;
                float chS = 0, hpS = 0, fiS = 0, chMax = 0, fiMax = 0; int n = 0;
                for (int f = 0; f < 78; f++)
                {
                    yield return new WaitForEndOfFrame();
                    if (f >= 20) { chS += PlayerBodyPose.ClipChestYaw; hpS += PlayerBodyPose.ClipHipYaw; fiS += PlayerBodyPose.ChestYaw; n++; chMax = Mathf.Max(chMax, Mathf.Abs(PlayerBodyPose.ClipChestYaw)); fiMax = Mathf.Max(fiMax, Mathf.Abs(PlayerBodyPose.ChestYaw)); }
                    if (f % 2 == 0) { var shot = ScreenCapture.CaptureScreenshotAsTexture(); File.WriteAllBytes(Path.Combine(outDir, $"film_strafe_{fr++:000}.png"), shot.EncodeToPNG()); Destroy(shot); }
                    yield return null;
                }
                Time.captureFramerate = 0; player.moveInput = Vector2.zero;
                log.WriteLine($"strafe {nm}: clip turns the shoulders {chS / n:F0} deg (most {chMax:F0}), the hips {hpS / n:F0} deg; shoulders in the end {fiS / n:F0} deg (most {fiMax:F0}); twist {player.Twist:F0}; speed {player.Speed:F1}"); log.Flush();
            }
            log.WriteLine("done"); log.Close();
            Application.Quit(); yield break;
        }
        if (System.Environment.CommandLine.Contains("-gaitonly"))
        {
            // just the legs: third person, the clips' own paces, then each way of moving with the foot-slip measure
            foreach (var en in EnemyAI.All.ToArray()) if (en) Destroy(en.gameObject);
            var sp = FindFirstObjectByType<EnemySpawner>(); if (sp) sp.enabled = false;
            var w0 = player.GetComponent<WeaponController>(); if (w0) w0.SetView(false);
            cam.pitch = 8f; yield return new WaitForSeconds(0.6f);
            yield return Calibrate();
            yield return Step("idle", Vector2.zero, 1f);
            // each way of moving from the start point, turned to where the ground ahead is clear for the whole run (from
            // the start of the street the sprint met a bench and the sidestep a wall: the feet skated on the shove)
            yield return Open(Vector2.up, 3f, 2.2f); yield return Step("walk", Vector2.up, 3f, walk: true);
            yield return Open(Vector2.up, 3f, 5f); yield return Step("run", Vector2.up, 3f);
            yield return Open(Vector2.up, 2.5f, 7.6f); yield return Step("sprint", Vector2.up, 2.5f, sprint: true);
            yield return Open(Vector2.down, 3f, 5f); yield return Step("back", Vector2.down, 3f);
            yield return Open(Vector2.left, 3f, 5f); yield return Step("strafe left", Vector2.left, 3f);
            yield return Open(Vector2.right, 3f, 5f); yield return Step("strafe right", Vector2.right, 3f);
            yield return Open(Vector2.down, 3f, 2.2f); yield return Step("walk back", Vector2.down, 3f, walk: true);
            yield return Open(Vector2.up, 3f, 2.2f); yield return Step("crouch walk", Vector2.up, 3f, crouch: true);
            yield return Step("look aside", Vector2.zero, 0.4f, turn: -80f);
            log.WriteLine("done"); log.Close();
            Application.Quit(); yield break;
        }
        if (System.Environment.CommandLine.Contains("-knifeonly") || System.Environment.CommandLine.Contains("-griponly"))
        {
            yield return Shooting();
            log.WriteLine("done"); log.Close();
            Application.Quit(); yield break;
        }
        yield return SeafrontShots();
        yield return Shooting(); if (quitting) yield break;
        yield return Combat();
        yield return EnemyMovement();
        yield return EnemyWatch();
        cam.yaw = startYaw; cam.pitch = 8f;                                  // face the way we started
        // from the knife target this heading runs into a median palm: sprint into it, then back off -
        // the player must come free again (he used to stay wedged in the trunk)
        yield return Step("bump walk", Vector2.up, 2f, walk: true);
        yield return Step("bump run", Vector2.up, 2f);
        yield return Step("bump sprint", Vector2.up, 2f, sprint: true);
        yield return Shot("bump_palm.png");
        yield return Step("bump back off", Vector2.down, 1.5f);
        yield return Step("bump strafe", Vector2.left, 1.5f);
        // the movement steps run from the start point, on open ground
        var pcc = player.GetComponent<CharacterController>();
        pcc.enabled = false; player.transform.position = startPos; pcc.enabled = true;
        player.moveInput = Vector2.zero;
        yield return new WaitForSeconds(0.3f);
        yield return NeverStuck();
        var wcv = player.GetComponent<WeaponController>(); if (wcv) wcv.SetView(false);
        yield return new WaitForSeconds(0.4f);
        yield return Shot("play_start.png");
        yield return Calibrate();
        yield return Step("idle", Vector2.zero, 1f);
        yield return Step("walk", Vector2.up, 2f, walk: true);
        yield return Shot("play_walk.png");
        log.WriteLine($"third person, ready: butt plate {PlayerBodyPose.LastButtGap * 100:F1} cm from the shoulder pocket");
        yield return InspectBody("tp_stance_front.png", new Vector3(0.7f, 1.5f, 2.3f), new Vector3(0.05f, 1.3f, 0f));
        yield return InspectBody("tp_stance_side.png", new Vector3(2.2f, 1.45f, 0.5f), new Vector3(0f, 1.3f, 0.3f));
        player.aiming = true; var wA = player.GetComponent<WeaponController>(); if (wA) wA.aimHeld = true;
        yield return new WaitForSeconds(0.5f);
        yield return InspectBody("tp_stance_aiming.png", new Vector3(1.6f, 1.6f, 1.6f), new Vector3(0.05f, 1.35f, 0.2f));
        if (wA) wA.aimHeld = false;
        // the sprint on open ground, pictured while he is still running (the later sprint shot catches him at the
        // sea wall), then back to where he was so the steps after this are as before
        {
            var back = player.transform.position; player.aiming = false;
            player.moveInput = Vector2.up; player.sprint = true;
            yield return new WaitForSeconds(0.9f);
            for (int k = 0; k < 3; k++) { yield return InspectBody($"tp_run_side_{k}.png", new Vector3(2.4f, 1.7f, 0.6f), new Vector3(0f, 1.0f, 0.3f)); yield return new WaitForSeconds(0.11f); }
            yield return InspectBody("tp_run_front.png", new Vector3(0.5f, 1.4f, 3.2f), new Vector3(0f, 1.1f, 0f));
            yield return InspectBody("tp_run_back.png", new Vector3(-0.8f, 1.6f, -2.6f), new Vector3(0f, 1.15f, 0f));
            // film: a low tracking camera beside him as a film crew would shoot it, at a steady 30 frames a second of
            // game time (film_<take>_NNN.png, joined into a clip afterwards) - the sprint, then the run, then a slow walk
            yield return FilmTakes();
            log.WriteLine($"third person, open-ground sprint: butt plate {PlayerBodyPose.LastButtGap * 100:F1} cm from where the carry puts it");
            player.moveInput = Vector2.zero; player.sprint = false;
            yield return new WaitForSeconds(0.5f);
            pcc.enabled = false; player.transform.position = back; pcc.enabled = true;
            yield return new WaitForSeconds(0.3f);
        }
        yield return Step("run", Vector2.up, 2f);
        yield return Shot("play_run.png");
        yield return Step("sprint", Vector2.up, 2f, sprint: true);
        yield return Shot("fp_sprint.png");
        yield return InspectBody("tp_sprint_carry.png", new Vector3(2.0f, 1.5f, 1.8f), new Vector3(0f, 1.3f, 0.2f));
        log.WriteLine($"third person, sprint: rifle carried up, butt plate {PlayerBodyPose.LastButtGap * 100:F1} cm from the top of the shoulder");
        yield return Step("strafe left", Vector2.left, 1.5f);
        yield return Shot("play_strafe.png");
        yield return Step("back", Vector2.down, 1.5f);
        yield return Step("crouch walk", Vector2.up, 2f, crouch: true);
        yield return Shot("play_crouch.png");
        yield return Step("turn", Vector2.zero, 1f, turn: 90f);
        yield return Shot("play_turn.png");
        yield return Step("look aside", Vector2.zero, 0.4f, turn: -80f);
        yield return Shot("play_look_aside.png");                             // standing, looking 30 degrees off: the torso should turn, not the feet
        yield return Step("turn settle", Vector2.zero, 0.8f);
        player.jumpPressed = true;
        yield return Step("jump", Vector2.up, 0.35f);
        yield return Shot("play_jump.png");
        yield return Step("land", Vector2.zero, 1f);
        // third person once, to show the soldier with the new rifle
        var wc = player.GetComponent<WeaponController>();
        if (wc) { wc.SetView(false); yield return new WaitForSeconds(0.5f); yield return Shot("tp_view.png"); wc.SetView(true); yield return new WaitForSeconds(0.3f); }
        yield return Cars();
        yield return BuildingGlass();
        yield return Showcase();
        yield return Wounds();
        { yield return Pkm(); yield return Saw(); yield return Loadout(); }
        yield return Boundary();
        yield return Swim();
        log.WriteLine("done"); log.Close();
        Application.Quit();
    }
}
