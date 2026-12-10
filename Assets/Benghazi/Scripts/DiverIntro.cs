using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// The opening of the story, as the owner asked for it: the hero comes in from the sea the way a combat swimmer
// does, alone, and the player takes over only when he is in position behind the rocks.
//   1  the sea      he surfaces offshore and swims in with the combat side stroke (low, no splash), a long lens
//                   on him from the waterline
//   2  the beach    he wades out, kneels on the sand and takes off his kit: the mask and mouthpiece first, then
//                   the closed-circuit rebreather (chest-mounted, the kind that lets no bubbles up), lifted over his
//                   head and left on the sand. His rifle comes up.
//   3  the rocks    crouched, he moves up to the boulder under the seawall
//   4  his eyes     the camera goes into his head; he looks right along the beach, left, up at the roofs and the
//                   seawall, down at the ground in front of him, and back to the Corniche - then the controls are
//                   the player's.
// It is ONE take with the player's own body: no teleport, nothing that jumps. Space / Enter / (A) skips it.
// (It used to be a 4 s fly-over whose camera the player's camera rig overwrote every frame, so what was seen was
// the player standing on the Corniche for 4 s and then thrown down onto the beach.)
[DefaultExecutionOrder(500)]                 // after the camera rig (0) and the body (PlayerBodyPose, 200)
public class DiverIntro : MonoBehaviour
{
    public static bool Running, OwnsCamera;
    // the kit comes off at this pace against the times written in Kit() (owner, 8 Dec 2026: brisk, no stretching: 2.8 s, not 3.5)
    const float DoffPace = 0.8f;
    /// <summary>Any cut scene on screen (the diver intro, the truck taken, the boat in): the HUD stands aside for it.</summary>
    public static bool AnyCine => Running || MountedGun.Cine || MissionDirector.CineCam;
    public static string Phase = "", Report = "";
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Running = OwnsCamera = false; Phase = Report = ""; PlayerBodyPose.ScriptW = 0; }

    public bool Done { get; private set; }
    PlayerController pc; WeaponController wc; ThirdPersonCamera rig; Camera cam; Animator anim; PlayerBodyPose body;
    Transform hips, chest, neck, head, armL, armR;
    Vector3 rock, shore, doffAt, start, sea, land, side, lineAt; float lineYaw;
    readonly Dictionary<Renderer, UnityEngine.Rendering.ShadowCastingMode> shown = new();
    float sceneT, doffT = -1, blendT = -1, camFov = 50f; Vector3 camVel, blendFromPos; Quaternion blendFromRot;
    int shot;                                  // 1 sea, 2 beach, 3 kit off at the rock, 4 eyes
    float nextCalm; int calmed;
    Coroutine run;

    public static DiverIntro Play(PlayerController pc, WeaponController wc, ThirdPersonCamera rig, Vector3 rockSpot, Vector3 seaDir, Vector3 lineAt)
    {
        var d = new GameObject("Diver intro").AddComponent<DiverIntro>();
        d.Setup(pc, wc, rig, rockSpot, seaDir, lineAt);
        return d;
    }

    void Setup(PlayerController p, WeaponController w, ThirdPersonCamera r, Vector3 rockSpot, Vector3 seaDir, Vector3 line)
    {
        pc = p; wc = w; rig = r; cam = Camera.main; rock = rockSpot; lineAt = line;
        anim = pc.GetComponentInChildren<Animator>(); body = pc.GetComponent<PlayerBodyPose>();
        if (anim)
        {
            hips = anim.GetBoneTransform(HumanBodyBones.Hips); neck = anim.GetBoneTransform(HumanBodyBones.Neck); head = anim.GetBoneTransform(HumanBodyBones.Head);
            chest = anim.GetBoneTransform(HumanBodyBones.UpperChest) ?? anim.GetBoneTransform(HumanBodyBones.Chest) ?? anim.GetBoneTransform(HumanBodyBones.Spine);
            armL = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm); armR = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        }
        var toLine = lineAt - rock; toLine.y = 0; lineYaw = Mathf.Atan2(toLine.x, toLine.z) * Mathf.Rad2Deg;
        if (!anim || !hips || !head || !chest || !armL || !armR || !cam || !Route(seaDir))
        {
            Report = "no route from the sea to the rock (or no body): the scene is skipped";
            Done = true; Destroy(gameObject); return;
        }
        // into the water, facing the shore
        Place(start, Yaw(land));
        pc.externalInput = true; pc.frozen = false; pc.crouch = pc.prone = false; pc.sprint = false; pc.moveInput = Vector2.zero;
        if (wc) { wc.externalInput = true; wc.frozen = false; wc.fireHeld = wc.aimHeld = false; if (wc.View) wc.View.visible = false; }
        if (rig) rig.externalInput = true;
        // the body is drawn (in first person it only casts its shadow); the rifle is slung until he is out of his kit
        foreach (var rr in pc.GetComponentsInChildren<Renderer>(true))
        {
            if (cam && rr.transform.IsChildOf(cam.transform)) continue;
            shown[rr] = rr.shadowCastingMode; rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }
        // his weapons are on him the whole way: the gun he will fight with slung on his back while he swims, up in his
        // hands as soon as he finds his feet, hanging on its sling while his hands take the kit off (BodyGear.hang);
        // the other long gun on his back, the knife and the grenades on his vest
        BuildKit();
        Running = OwnsCamera = true; shot = 1; Phase = "sea";
        Report = $"route: in the sea {Vector3.Distance(start, shore):F0} m out, waterline {Vector3.Distance(shore, rock):F1} m from the rock, kit off {Vector3.Distance(doffAt, rock):F1} m from it";
        Debug.Log("[intro] " + Report);
        LateUpdate();                         // the very first frame drawn is already the sea
        run = StartCoroutine(Run());
    }

    // ---------- the way in: from the rock straight out to sea, the first clear line of the shore ----------
    bool Route(Vector3 seaDir)
    {
        seaDir.y = 0; if (seaDir.sqrMagnitude < 0.01f) return false; seaDir.Normalize();
        foreach (float turn in new[] { 0f, 20f, -20f, 40f, -40f, 60f, -60f })
        {
            var s = Quaternion.Euler(0, turn, 0) * seaDir;
            float shoreD = -1, deepD = -1; bool blocked = false; float prevY = Ground(rock, rock.y);
            for (float d = 0.75f; d <= 70f; d += 0.75f)
            {
                var p = rock + s * d; float gy = Ground(p, prevY);
                if (shoreD < 0)
                {
                    // dry ground to cross: nothing more than a step up in the way, nothing at knee height
                    var a = rock + s * (d - 0.75f); a.y = prevY + 0.6f; var b = p; b.y = gy + 0.6f;
                    if (gy - prevY > 0.45f || Physics.Linecast(a, b, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) { blocked = true; break; }
                    if (gy < PlayerController.WaterLevel - 0.02f) shoreD = d;
                }
                else if (gy < PlayerController.WaterLevel - PlayerController.SwimDepth - 0.5f) { deepD = d; break; }
                prevY = gy;
            }
            if (blocked || shoreD < 0) continue;
            sea = s; land = -s; side = Vector3.Cross(Vector3.up, s).normalized;
            shore = rock + s * shoreD; shore.y = Ground(shore, PlayerController.WaterLevel);
            // the kit comes off behind the rock, not out on the open sand (a man kneeling on the beach is the first
            // thing a sentry on the seawall sees)
            doffAt = rock;
            start = deepD > 0 ? rock + s * Mathf.Min(deepD + 2.5f, 60f) : rock + s * (shoreD + 8f);
            start.y = deepD > 0 ? PlayerController.WaterLevel - PlayerController.FloatDepth : Ground(start, PlayerController.WaterLevel) + 0.02f;
            return true;
        }
        return false;
    }

    float Ground(Vector3 p, float fallback)
    {
        float best = float.MinValue;
        foreach (var h in Physics.RaycastAll(new Vector3(p.x, 16f, p.z), Vector3.down, 40f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (!h.collider.transform.IsChildOf(pc.transform) && h.point.y > best) best = h.point.y;
        return best > float.MinValue ? best : fallback;
    }

    static float Yaw(Vector3 d) => Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
    static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }

    void Place(Vector3 p, float yaw)
    {
        var cc = pc.GetComponent<CharacterController>(); if (cc) cc.enabled = false;
        pc.transform.SetPositionAndRotation(p, Quaternion.Euler(0, yaw, 0)); pc.yaw = yaw;
        if (cc) cc.enabled = true;
        if (rig) rig.yaw = yaw;
    }

    void Steer(Vector3 to, bool walk, bool crouch, float speed = 1f)
    {
        var d = to - pc.transform.position; d.y = 0;
        float yaw = Yaw(d); pc.yaw = Mathf.MoveTowardsAngle(pc.yaw, yaw, 160f * Time.deltaTime); if (rig) rig.yaw = pc.yaw;
        pc.walk = walk; pc.crouch = crouch; pc.sprint = false;
        pc.moveInput = new Vector2(0, Mathf.Clamp01(d.magnitude / 0.8f) * speed);
    }

    // ---------- the scene ----------
    IEnumerator Run()
    {
        // 1  swim in and wade out (he keeps low: crouched as soon as the water is under his waist)
        float t = 0;
        float Wet() => PlayerController.WaterLevel - pc.transform.position.y;       // (his own WaterDepth is a frame behind the move into the sea)
        while ((pc.Swimming || Wet() > 0.25f) && t < 25f)
        {
            Steer(rock, false, !pc.Swimming && Wet() < 0.7f);
            t += Time.deltaTime; yield return null;
        }
        Report += $"; out of the water after {sceneT:F1} s";
        // 2  over the open sand to the rock, fast and low, the last metres crouched
        shot = 2; Phase = "beach"; t = 0;
        while (Flat(pc.transform.position, rock) > 0.35f && t < 12f)
        {
            float left = Flat(pc.transform.position, rock);
            Steer(rock, false, left < 3.5f, left < 3.5f ? 0.8f : 1f);
            t += Time.deltaTime; yield return null;
        }
        if (Flat(pc.transform.position, rock) > 1f) { Report += "; did not reach the rock (placed)"; Place(rock, pc.yaw); }
        Report += $"; at the rock after {sceneT:F1} s";
        // 3  down on one knee behind the rock, the rock between him and the Corniche: mask and rebreather off, the
        //    kit left on the sand at his left hand
        shot = 3; Phase = "kit";
        pc.moveInput = Vector2.zero; pc.crouch = true; pc.walk = true;
        yield return new WaitForSeconds(0.25f);
        doffT = 0;
        while (doffT < 3.5f) yield return null;
        yield return new WaitForSeconds(0.15f);
        // 4  into his eyes, and he looks round
        shot = 4; Phase = "eyes";
        if (rig) { rig.yaw = pc.yaw; rig.pitch = 2f; }
        blendFromPos = cam.transform.position; blendFromRot = cam.transform.rotation; blendT = 0; OwnsCamera = false;
        float y0 = Mathf.MoveTowardsAngle(pc.yaw, lineYaw, 360f);
        var looks = new (float yaw, float pitch, float move, float hold)[]
        {
            // (Dec 2026, the defects log: 7.8 s in all read slow for a man on a hostile beach, then 5.3 s; owner, 8 Dec 2026:
            // "no artificial slowness" - now 3.3 s: right, left, up, down, each a quick sure turn of the head and a short
            // look, then straight back onto the line and the controls are his)
            (y0, 2f, 0.40f, 0.05f),          // to the Corniche
            (y0 + 48f, -3f, 0.42f, 0.22f),   // right, along the beach
            (y0 - 45f, -3f, 0.55f, 0.22f),   // left
            (y0 - 10f, -20f, 0.36f, 0.20f),  // up: the seawall, the roofs
            (y0 + 5f, 14f, 0.36f, 0.12f),    // down: the ground in front of him
            (y0, 1f, 0.30f, 0f),             // and on the line
        };
        float fy = rig ? rig.yaw : pc.yaw, fp = rig ? rig.pitch : 0;
        foreach (var l in looks)
        {
            for (float k = 0; k < l.move; k += Time.deltaTime)
            {
                float e = Mathf.SmoothStep(0, 1, k / l.move);
                if (rig) { rig.yaw = Mathf.LerpAngle(fy, l.yaw, e); rig.pitch = Mathf.Lerp(fp, l.pitch, e); pc.yaw = rig.yaw; }
                yield return null;
            }
            fy = l.yaw; fp = l.pitch;
            if (rig) { rig.yaw = fy; rig.pitch = fp; pc.yaw = fy; }
            yield return new WaitForSeconds(l.hold);
        }
        Finish(false);
    }

    void Update()
    {
        if (!Running || GameStart.MenuOpen) return;
        sceneT += Time.deltaTime;
        if (doffT >= 0 && doffT < 3.5f) doffT += Time.deltaTime / DoffPace;
        // the district does not know he is coming: men who come into the world alerted (the street garrisons) stand easy
        if (Time.time >= nextCalm) { nextCalm = Time.time + 0.25f; foreach (var e in EnemyAI.All) if (e && !e.IsDead && e.Alerted) { e.Unaware(); calmed++; } }
        var k = Keyboard.current; var g = Gamepad.current;
        if (sceneT > 0.4f && ((k != null && (k.spaceKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame)) || (g != null && g.buttonSouth.wasPressedThisFrame))) Finish(true);
    }

    void Finish(bool skipped)
    {
        if (Done) return;
        if (run != null) StopCoroutine(run);
        if (skipped)
        {
            Report += $"; skipped at {sceneT:F1} s ({Phase})";
            kitDown = true; doffT = 3.5f; PlaceKitDown();
            if (Flat(pc.transform.position, rock) > 0.6f) Place(rock, lineYaw);
            if (rig) { rig.yaw = lineYaw; rig.pitch = 1f; } pc.yaw = lineYaw;
        }
        PlayerBodyPose.ScriptW = 0;
        foreach (var e in EnemyAI.All) if (e && !e.IsDead && e.Alerted) { e.Unaware(); calmed++; }
        Report += $"; {calmed} men who came alerted stood easy";
        if (wc && wc.Gear) wc.Gear.hang = false;
        foreach (var kv in shown) if (kv.Key) kv.Key.shadowCastingMode = kv.Value;
        if (wc && wc.View) wc.View.visible = wc.FirstPersonBody;          // (only through his eyes: in third person the arms stood in front of the camera)
        pc.moveInput = Vector2.zero; pc.crouch = true; pc.prone = false; pc.walk = false;
        Running = OwnsCamera = false; blendT = -1; Phase = "done"; Done = true;
        Report += $"; the player has the controls at {sceneT:F1} s, {Flat(pc.transform.position, rock):F2} m from the rock";
        Debug.Log("[intro] " + Report);
        enabled = false;
    }

    // ---------- the kit: a chest-mounted closed-circuit rebreather, its two hoses, the mask ----------
    Transform unit, mask, mouth, hoseL, hoseR; bool kitDown; Vector3 unitDownPos; Quaternion unitDownRot;
    void BuildKit()
    {
        var black = Rp.Lit("Rebreather rubber", new Color(0.05f, 0.055f, 0.06f), 0f, 0.35f);
        var olive = Rp.Lit("Rebreather case", new Color(0.13f, 0.14f, 0.11f), 0.05f, 0.3f);
        var glass = Rp.Lit("Mask glass", new Color(0.16f, 0.22f, 0.26f), 0.4f, 0.92f);
        unit = new GameObject("Rebreather").transform;
        Part(unit, PrimitiveType.Cube, olive, new Vector3(0, 0, 0), new Vector3(0.30f, 0.25f, 0.11f));             // the case
        Part(unit, PrimitiveType.Cylinder, black, new Vector3(0, 0.135f, 0.005f), new Vector3(0.11f, 0.13f, 0.11f), Quaternion.Euler(0, 0, 90));   // the canister lid across the top
        Part(unit, PrimitiveType.Cube, black, new Vector3(0.155f, 0.02f, 0), new Vector3(0.012f, 0.2f, 0.09f));   // side rails
        Part(unit, PrimitiveType.Cube, black, new Vector3(-0.155f, 0.02f, 0), new Vector3(0.012f, 0.2f, 0.09f));
        Part(unit, PrimitiveType.Cube, black, new Vector3(0, -0.04f, -0.06f), new Vector3(0.36f, 0.04f, 0.012f)); // the waist strap behind it
        Part(unit, PrimitiveType.Cylinder, olive, new Vector3(0.1f, -0.07f, 0.06f), new Vector3(0.05f, 0.03f, 0.05f), Quaternion.Euler(90, 0, 0)); // the oxygen valve
        mask = new GameObject("Diving mask").transform;
        Part(mask, PrimitiveType.Cube, black, Vector3.zero, new Vector3(0.165f, 0.075f, 0.035f));
        Part(mask, PrimitiveType.Cube, glass, new Vector3(0, 0.002f, 0.018f), new Vector3(0.135f, 0.052f, 0.006f));
        Part(mask, PrimitiveType.Cube, black, new Vector3(0, 0.01f, -0.06f), new Vector3(0.17f, 0.018f, 0.1f));  // the strap round the head
        mouth = new GameObject("Mouthpiece").transform;
        Part(mouth, PrimitiveType.Cube, black, Vector3.zero, new Vector3(0.075f, 0.035f, 0.045f));
        hoseL = Hose(black); hoseR = Hose(black);
    }

    static Transform Part(Transform parent, PrimitiveType type, Material m, Vector3 pos, Vector3 scale, Quaternion? rot = null)
    {
        var go = GameObject.CreatePrimitive(type); DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false); go.transform.localPosition = pos; go.transform.localRotation = rot ?? Quaternion.identity; go.transform.localScale = scale;
        go.GetComponent<MeshRenderer>().sharedMaterial = m; return go.transform;
    }

    static Transform Hose(Material m)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder); DestroyImmediate(go.GetComponent<Collider>()); go.name = "Breathing hose";
        go.GetComponent<MeshRenderer>().sharedMaterial = m; return go.transform;
    }

    static void Stretch(Transform hose, Vector3 a, Vector3 b, float r)
    {
        var d = b - a; float len = Mathf.Max(d.magnitude, 0.01f);
        hose.SetPositionAndRotation((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.up, d / len));
        hose.localScale = new Vector3(r * 2, len * 0.5f, r * 2);
    }

    void PlaceKitDown()
    {
        if (!unit) return;
        if (unitDownPos == Vector3.zero) Ground_KitSpot();
        unit.SetPositionAndRotation(unitDownPos, unitDownRot);
        mask.SetPositionAndRotation(unitDownPos + unitDownRot * new Vector3(0.05f, 0.1f, 0.09f), unitDownRot * Quaternion.Euler(-20, 15, 0));
        mouth.SetPositionAndRotation(unitDownPos + unitDownRot * new Vector3(-0.04f, 0.05f, 0.08f), unitDownRot);
        Hoses();
    }

    void Ground_KitSpot()
    {
        var p = doffAt + side * 0.6f + sea * 0.1f;          // on the sand at his left hand (he faces the rock), towards the camera
        float gy = Ground(p, doffAt.y);
        // lying on its back on the sand, the lid towards the sea
        unitDownRot = Quaternion.LookRotation(Vector3.up, sea) * Quaternion.Euler(0, 0, 8);
        unitDownPos = new Vector3(p.x, gy + 0.058f, p.z);
    }

    void Hoses()
    {
        Vector3 top = unit.position + unit.up * 0.13f + unit.forward * 0.03f;
        Stretch(hoseL, top - unit.right * 0.1f, mouth.position - mouth.right * 0.03f, 0.016f);
        Stretch(hoseR, top + unit.right * 0.1f, mouth.position + mouth.right * 0.03f, 0.016f);
    }

    void LateUpdate()
    {
        if (!Running) return;
        Kit();
        Shoot();
    }

    void Kit()
    {
        if (!unit || !hips || !head) return;
        // the body's own frame, from its bones (it is flat in the water, upright on the beach)
        Vector3 nk = neck ? neck.position : head.position;
        Vector3 upB = (nk - hips.position).normalized, rightB = (armR.position - armL.position).normalized;
        Vector3 fwdB = Vector3.Cross(rightB, upB).normalized;
        Vector3 upH = neck ? (head.position - neck.position).normalized : upB; Vector3 fwdH = Vector3.Cross(rightB, upH).normalized;
        var bodyRot = Quaternion.LookRotation(fwdB, upB); var headRot = Quaternion.LookRotation(fwdH, upH);
        Vector3 unitWorn = chest.position + fwdB * 0.155f - upB * 0.05f;
        Vector3 maskWorn = head.position + upH * 0.085f + fwdH * 0.098f;
        Vector3 mouthWorn = head.position + upH * 0.02f + fwdH * 0.112f;
        if (kitDown) { PlaceKitDown(); return; }
        if (doffT < 0)
        {
            unit.SetPositionAndRotation(unitWorn, bodyRot); mask.SetPositionAndRotation(maskWorn, headRot); mouth.SetPositionAndRotation(mouthWorn, headRot);
            Hoses(); return;
        }
        // taking it off (see the notes at the top): the times are seconds since he knelt
        float t = doffT;
        static float S(float x, float a, float b) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, x));
        if (unitDownPos == Vector3.zero) Ground_KitSpot();
        // the mask and mouthpiece: off the face, forward and down, onto the top of the case
        Vector3 onCase(Vector3 casePos, Quaternion caseRot) => casePos + caseRot * new Vector3(0.04f, 0.2f, 0.07f);
        float off = S(t, 0.55f, 1.2f);
        // the case: on the chest until 1.45 s; up over his head (1.45-2.15); down onto the sand in front of him (2.15-2.95)
        float up = S(t, 1.45f, 2.15f), down = S(t, 2.15f, 2.95f);
        Vector3 overHead = head.position + upB * 0.1f + fwdB * 0.3f;
        Vector3 cp = Vector3.Lerp(Vector3.Lerp(unitWorn, overHead, up), unitDownPos, down) + Vector3.up * (Mathf.Sin(down * Mathf.PI) * 0.12f);
        Quaternion cr = Quaternion.Slerp(Quaternion.Slerp(bodyRot, bodyRot * Quaternion.Euler(-35, 0, 0), up), unitDownRot, down);
        unit.SetPositionAndRotation(cp, cr);
        var mPos = Vector3.Lerp(maskWorn, onCase(cp, cr), off) + fwdB * (Mathf.Sin(off * Mathf.PI) * 0.14f);
        var mRot = Quaternion.Slerp(headRot, cr * Quaternion.Euler(-20, 15, 0), off);
        mask.SetPositionAndRotation(mPos, mRot);
        mouth.SetPositionAndRotation(Vector3.Lerp(mouthWorn, cp + cr * new Vector3(-0.04f, 0.15f, 0.08f), off) + fwdB * (Mathf.Sin(off * Mathf.PI) * 0.1f), Quaternion.Slerp(headRot, cr, off));
        Hoses();
        // the hands: to the mask, take it off, to the sides of the case, lift it over his head and set it down
        float w = S(t, 0f, 0.5f) * (1 - S(t, 2.95f, 3.4f));
        Vector3 hl, hr;
        if (t < 1.2f) { hl = mPos - rightB * 0.08f; hr = mPos + rightB * 0.08f; }
        else
        {
            var r = unit.right; float g = S(t, 1.2f, 1.45f);
            hl = Vector3.Lerp(mPos - rightB * 0.08f, cp - r * 0.17f, g); hr = Vector3.Lerp(mPos + rightB * 0.08f, cp + r * 0.17f, g);
        }
        PlayerBodyPose.ScriptW = w; PlayerBodyPose.ScriptL = hl; PlayerBodyPose.ScriptR = hr;
        // the gun hangs on its sling while the hands are on the kit, and comes back up into them as they leave the case
        if (wc && wc.Gear) wc.Gear.hang = t > 0.12f && t < 2.95f;
        if (t >= 3.5f) { kitDown = true; PlayerBodyPose.ScriptW = 0; }
    }

    // ---------- the camera ----------
    void Shoot()
    {
        if (!cam) return;
        float dt = Mathf.Max(Time.deltaTime, 1e-4f);
        if (shot == 4)
        {
            // the rig has put the camera in his eyes this frame (it runs first): come in from where we were
            if (blendT < 0) return;
            blendT += dt; float e = Mathf.SmoothStep(0, 1, blendT / 1.1f);
            if (e > 0.82f)
            {
                if (wc && wc.View && !wc.View.visible) wc.View.visible = wc.FirstPersonBody;
                foreach (var kv in shown) if (kv.Key) kv.Key.shadowCastingMode = kv.Value;
            }
            if (e >= 1f) { blendT = -1; return; }
            cam.transform.SetPositionAndRotation(Vector3.Lerp(blendFromPos, cam.transform.position, e), Quaternion.Slerp(blendFromRot, cam.transform.rotation, e));
            cam.fieldOfView = Mathf.Lerp(camFov, cam.fieldOfView, e);
            return;
        }
        Vector3 pos, look; float fov;
        Vector3 hd = head ? head.position : pc.transform.position + Vector3.up * 1.6f;
        if (shot == 1)
        {
            // from the waterline, low over the water, a long lens on the swimmer coming in
            pos = shore + side * 3.2f + land * 1.4f; pos.y = Mathf.Max(Ground(pos, shore.y) + 0.45f, PlayerController.WaterLevel + 0.55f);
            look = hd + Vector3.up * 0.05f;
            float d = Vector3.Distance(pos, look);
            fov = Mathf.Clamp(2f * Mathf.Atan(1.7f / d) * Mathf.Rad2Deg, 9f, 50f);
            cam.transform.position = pos;
        }
        else if (shot == 3)
        {
            // beside him, a little to seaward, at the height of his head when he kneels: his profile, the rock and the
            // Corniche beyond it
            pos = rock + side * 2.3f + sea * 0.8f; pos.y = Mathf.Max(Ground(pos, rock.y) + 1.1f, rock.y + 1.05f);
            look = Vector3.Lerp(pc.transform.position + Vector3.up * 0.45f, hd, 0.5f);     // low enough to have the kit on the sand in the picture
            fov = 50f;
            if (Vector3.Distance(cam.transform.position, pos) > 3f) { cam.transform.position = pos; camVel = Vector3.zero; }   // a cut
            else cam.transform.position = Vector3.SmoothDamp(cam.transform.position, pos, ref camVel, 0.3f);
        }
        else
        {
            // behind him and over his right shoulder as he runs up the beach to the rock
            var f = pc.transform.forward;
            pos = pc.transform.position - f * 2.6f + pc.transform.right * 0.7f + Vector3.up * 1.5f;
            look = pc.transform.position + f * 5f + Vector3.up * 0.7f;
            fov = 55f;
            if (Vector3.Distance(cam.transform.position, pos) > 8f) { cam.transform.position = pos; camVel = Vector3.zero; }   // the cut from the waterline
            else cam.transform.position = Vector3.SmoothDamp(cam.transform.position, pos, ref camVel, 0.3f);
        }
        var want = Quaternion.LookRotation(look - cam.transform.position);
        cam.transform.rotation = shot == 1 && sceneT < 0.05f ? want : Quaternion.Slerp(cam.transform.rotation, want, 1 - Mathf.Exp(-9f * dt));
        camFov = Mathf.Lerp(camFov, fov, 1 - Mathf.Exp(-4f * dt)); cam.fieldOfView = camFov; cam.nearClipPlane = 0.05f;
    }

    // ---------- the frame: black bars, a fade in, the words, how to skip ----------
    void OnGUI()
    {
        if (!Running || GameStart.MenuOpen || Event.current.type != EventType.Repaint) return;
        float w = Screen.width, h = Screen.height; UiKit.Ensure(h);
        float bars = shot == 4 ? Mathf.Lerp(h * 0.1f, 0, Mathf.Clamp01(blendT < 0 ? 1 : blendT / 1.1f)) : h * 0.1f;
        GUI.color = Color.black;
        GUI.DrawTexture(new Rect(0, 0, w, bars), Texture2D.whiteTexture); GUI.DrawTexture(new Rect(0, h - bars, w, bars), Texture2D.whiteTexture);
        float fade = 1 - Mathf.Clamp01(sceneT / 1.4f);
        if (fade > 0) { GUI.color = new Color(0, 0, 0, fade); GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture); }
        GUI.color = Color.white;
        string line = null;
        if (sceneT > 1.0f && sceneT < 6.5f) line = Loc.T("قبالة كورنيش بنغازي — قبيل الفجر", "Off the Benghazi Corniche - before dawn");
        else if (shot == 1 && sceneT >= 6.5f) line = Loc.T("غطّاس قتالي بجهاز تنفّس مغلق الدائرة: لا فقاعة واحدة تكشفه", "A combat swimmer on a closed-circuit rebreather: not one bubble gives him away");
        else if (shot == 2) line = Loc.T("إلى صخور الشاطئ تحت سور الكورنيش", "Up to the shore rocks under the Corniche seawall");
        else if (shot == 3) line = Loc.T("وحده على الشاطئ — الزورق ينتظر إشارته في عرض البحر", "Alone on the beach - the boat waits out at sea for his signal");
        if (line != null) UiKit.LabelShadow(new Rect(0, h - bars + bars * 0.22f, w, bars * 0.6f), UiKit.ShapeIfArabic(line), UiKit.StHudCenter, new Color(0.92f, 0.9f, 0.84f));
        UiKit.LabelShadow(new Rect(w * 0.7f, bars * 0.25f, w * 0.28f, bars * 0.5f), UiKit.ShapeIfArabic(Loc.T("[مسافة] تخطّي", "[SPACE] skip")), UiKit.StHudSmall, new Color(0.75f, 0.75f, 0.72f, 0.8f));
    }
}
