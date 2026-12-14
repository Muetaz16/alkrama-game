using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

// Benghazi.exe -tpsaimprobe [-aimtag <tag>]: over the shoulder, does the gun point where the crosshair is, and does the round
// go there (owner, Dec 2026: "the M249 pointed 35-45 deg to the right of the crosshair"). Writes
// ../unity_shots_urp/tpsaim_<tag>.log and tpsaim_<tag>_*.png. For every gun - AK-47, AK-74, FAL, G36, PKM, M249, SVD,
// RPG-7 - from either shoulder, the eyes level, 30 deg down and 25 up, a board 8, 20 and 50 m off along the crosshair's
// line, at the ready, on the sights and firing from the hip:
//   aim point   what the crosshair (the middle of the screen) hits, him left out
//   muzzle      the angle between the gun's bore (its forward) and the line from its muzzle to the aim point
//   shot        the round's own line (WeaponController.ShotFrom/ShotLine, before the spread and the zero's lift): its angle
//               to the aim point and how far past it it goes
//   hands       the support hand off its place on the gun (PlayerBodyPose.SupportGap); the butt off the shoulder
// and, standing still, with the eyes turned 40 deg off the feet: the same, and how far his chest is turned off the aim.
public class TpsAimProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-tpsaimprobe")) return;
        on = true; var go = new GameObject("TpsAimProbe"); DontDestroyOnLoad(go); go.AddComponent<TpsAimProbe>();
    }

    StreamWriter log; string dir, tag = "now"; int exceptions, errors;
    PlayerController pc; WeaponController wc; ThirdPersonCamera rig; Camera cam; Animator anim; Material wallMat; GameObject board;
    void L(string s) { log.WriteLine(s); log.Flush(); }
    void OnLog(string msg, string st, LogType t)
    {
        if (t == LogType.Exception) { exceptions++; if (exceptions <= 5) L("EXCEPTION " + msg + " | " + st.Split('\n').FirstOrDefault()); }
        else if (t == LogType.Error) { errors++; if (errors <= 5) L("ERROR " + msg); }
    }
    IEnumerator Shot(string file) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(dir, file)); yield return null; }

    Transform Held() => wc.GunFor(wc.current == 3 ? 4 : wc.current == 4 ? 3 : wc.current);
    bool Ray(Vector3 o, Vector3 d, out RaycastHit best)
    {
        best = default; float bd = float.MaxValue; bool any = false;
        foreach (var h in Physics.RaycastAll(o, d, 400f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            if (h.distance < bd && !h.collider.transform.IsChildOf(pc.transform)) { bd = h.distance; best = h; any = true; }
        return any;
    }
    Vector3 AimPoint(out float dist)
    {
        var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f));
        if (Ray(ray.origin, ray.direction, out var h)) { dist = h.distance; return h.point; }
        dist = 400f; return ray.origin + ray.direction * 400f;
    }
    void Board(float d)
    {
        // the board square to the crosshair's line, d metres off his eye (the camera's line, from the pivot over his shoulder)
        var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f));
        board.SetActive(true);
        board.transform.SetPositionAndRotation(ray.origin + ray.direction * d, Quaternion.LookRotation(ray.direction));
        board.transform.localScale = new Vector3(Mathf.Max(2f, d * 0.12f), Mathf.Max(2f, d * 0.12f), 0.1f);
        Physics.SyncTransforms();          // (the board's collider where the board is, for the raycasts of this same frame)
    }

    public class Row { public string gun, side, state; public float pitch, dist, muzzle, shot = -1, miss = -1, support, butt, chest; public bool shoulderOn, frozen, scope; }
    readonly List<Row> rows = new();

    IEnumerator Measure(string gun, string side, string state, float pitch, float d)
    {
        rig.pitch = pitch; Board(d);
        // (a reload has the gun in the clip's hands: not what is measured; the launcher is loaded by its own drill - waited for,
        //  never filled by hand: filled in the middle of it, its hands stayed off it for 10 s)
        wc.W.reserve = Mathf.Max(wc.W.reserve, 50);
        { float tw = Time.time; while ((wc.Reloading || pc.ArmsBusy || wc.W.mag <= 0 || pc.frozen) && Time.time - tw < 10f) yield return null; }       // (frozen: the game holds him for a scene)
        if (gun != "rpg" && wc.W.mag < 5) wc.W.mag = wc.W.magSize;
        wc.aimHeld = state == "ads"; wc.fireHeld = false; pc.aiming = state == "ads";
        yield return new WaitForSeconds(state == "ads" ? 0.7f : 0.6f);
        Board(d); yield return null;
        var r = new Row { gun = gun, side = side, state = state, pitch = pitch };
        // firing: the gun as it was when the round left it - the pose at the end of the frame before the shot (the shot is
        // fired in Update from that pose; the frame after, the recoil has the muzzle up)
        Vector3 fFwd = default, fMz = default, fAim = default; float fDist = 0f; bool fGot = false;
        if (state == "fire")
        {
            int was = WeaponController.ShotAt; wc.fireHeld = true;
            float t0 = Time.time;
            while (Time.time - t0 < 1.5f)
            {
                yield return new WaitForEndOfFrame();
                if (WeaponController.ShotAt != was) { fGot = true; break; }
                var g0 = Held(); var m0 = g0 ? GunFactory.Find(g0, "Muzzle") : null;
                if (g0) { fFwd = g0.forward; fMz = m0 ? m0.position : wc.Muzzle(); fAim = AimPoint(out fDist); }
                Board(d);
            }
            wc.fireHeld = false;
        }
        var aim = AimPoint(out r.dist);
        var g = Held(); var m = g ? GunFactory.Find(g, "Muzzle") : null; var mz = m ? m.position : wc.Muzzle();
        r.muzzle = g ? Vector3.Angle(g.forward, aim - mz) : -1f;
        if (fGot && fFwd != Vector3.zero) { r.muzzle = Vector3.Angle(fFwd, fAim - fMz); aim = fAim; r.dist = fDist; }
        if (state == "fire" && fGot)
        {
            r.shot = Vector3.Angle(WeaponController.ShotLine, aim - WeaponController.ShotFrom);
            var off = Vector3.ProjectOnPlane(aim - WeaponController.ShotFrom, WeaponController.ShotLine); r.miss = off.magnitude;
        }
        r.support = PlayerBodyPose.SupportGap; r.butt = PlayerBodyPose.LastButtGap; r.shoulderOn = PlayerBodyPose.LastButtGap >= 0f; r.frozen = pc.frozen; r.scope = rig.firstPerson;      // (the SVD on the sights is its scope: a first-person view, the third-person gun not seen)
        string rpgHands = "";
        if (gun == "rpg" && g)
        {
            float dl = PlayerBodyPose.RpgGapL, dr = PlayerBodyPose.RpgGapR;
            rpgHands = $"hands from the grips L {dl * 100f:F1} R {dr * 100f:F1} cm{(dl < 0 ? " [" + PlayerBodyPose.RpgWhy + "]" : "")}; "; r.support = Mathf.Max(dl, dr); r.butt = 0f; r.shoulderOn = true;
            if (!rig.firstPerson)
            {
                // (at the ready the head 2 cm or more off the tube; on the sights or firing the cheek on it: 0-8 mm - owner, 11 Dec 2026)
                bool weld = state == "ads"; var (cb, ch) = RpgClearance(pc.gameObject, g);          // (fired from the ready the head stays up: the weld is on the sights)
                rpgHands += RpgClearInfo + $"; the cheek {(weld ? "on" : "off")} - leaning {PlayerBodyPose.CheekNow:F1} deg (the head bone rolled {Vector3.SignedAngle(Vector3.ProjectOnPlane(pc.transform.up, pc.transform.forward), Vector3.ProjectOnPlane(pc.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Head).up, pc.transform.forward), pc.transform.forward):F1}); ";
                // (the standing rule: a shoulder-fired launcher from the right shoulder only, whatever X or the lean ask for)
                float onRight = Vector3.Dot(g.position - pc.transform.position, pc.transform.right); ruleRows++; if (onRight <= 0.05f || wc.LauncherLeft || PlayerBodyPose.MirroredNow) ruleBad++;
                rpgHands += $"the tube {onRight * 100f:F0} cm right of his middle (asked for the {side} shoulder); ";
                float cw = HeadAbove; rpgHands += $"the cheek over the bore {cw * 1000f:F1} mm off it; ";
                bool headOk = weld ? ch >= 0f && cw <= 0.008f : state == "fire" ? ch >= 0f && (ch >= 0.02f || cw <= 0.008f) : ch >= 0.02f;
                if (cb < 0f || cb > 0.006f || !headOk) rpgClash++; if (cb < 0f) rpgIn++; if (weld) { cheekRows++; if (ch >= 0f && cw <= 0.008f) cheekOk++; cheekMin = Mathf.Min(cheekMin, cw); cheekMax = Mathf.Max(cheekMax, cw); }
                rpgRows++; rpgMin = Mathf.Min(rpgMin, cb); rpgMax = Mathf.Max(rpgMax, cb);
            }
        }
        r.chest = Mathf.DeltaAngle(PlayerBodyPose.ChestYaw + pc.transform.eulerAngles.y, rig.yaw);
        rows.Add(r);
        L($"  {gun,-7} {side,-5} {(r.scope ? "scope" : state),-5} pitch {pitch,4:+0;-0} board {d,3:F0} m: aim at {r.dist,5:F1} m; muzzle {r.muzzle,5:F1} deg off it; " +
          (r.shot >= 0 ? $"shot {r.shot:F2} deg, passes {r.miss * 100f:F1} cm from it; " : "") +
          $"[pose: {PlayerBodyPose.MuzzleOffEnd:F1} deg to its own point {PlayerBodyPose.AimDist:F1} m, {Vector3.Distance(PlayerBodyPose.AimAtNow, aim) * 100f:F0} cm from the probe's] " + rpgHands + (r.butt < 0 && gun != "rpg" ? $"[off: {PlayerBodyPose.OffWhy}; reloading {wc.Reloading}] " : "") + $"drift {PlayerBodyPose.HoldDrift:F1} deg; support hand {(r.support < 0 ? "off" : (r.support * 100f).ToString("F1") + " cm")}{(r.support > 0.015f && gun != "rpg" ? " [" + PlayerBodyPose.SupportInfo + "]" : "")}; butt {(r.butt < 0 ? "OFF THE SHOULDER" : (r.butt * 100f).ToString("F1") + " cm")}; chest {r.chest:+0;-0} deg off the aim; held {(g ? g.name + " in " + (g.parent ? g.parent.name : "-") : "none")}");
    }

    // a row the game froze him in (a scene) is measured again, up to three times
    IEnumerator M(string gun, string side, string state, float pitch, float d)
    {
        for (int t = 0; t < 3; t++)
        {
            yield return Measure(gun, side, state, pitch, d);
            if (!rows[rows.Count - 1].frozen) yield break;
            rows.RemoveAt(rows.Count - 1); L("  (held frozen by the game: measured again)");
            float tw = Time.time; while (pc.frozen && Time.time - tw < 15f) yield return null;
        }
    }
    IEnumerator Gun(string gun, int slot)
    {
        wc.SelectSlot(slot); yield return new WaitForSeconds(1.4f);
        L($"[{gun}] {wc.W.name}: held {Held()?.name}");
        foreach (var side in new[] { "right", "left" })
        {
            wc.supportShoulder = side == "left"; yield return new WaitForSeconds(0.5f);
            foreach (var pitch in new[] { 0f, 30f, -25f })
                foreach (var d in new[] { 8f, 20f, 50f })
                    foreach (var st in new[] { "ready", "ads", "fire" })
                        yield return M(gun, side, st, pitch, d);
            // the pictures: 20 m, level, firing and on the sights
            rig.pitch = 0f; wc.aimHeld = false; pc.aiming = false; yield return new WaitForSeconds(0.6f); Board(20f);
            wc.fireHeld = true; yield return new WaitForSeconds(0.12f); Board(20f); yield return Shot($"tpsaim_{tag}_{gun}_{side}_fire.png"); wc.fireHeld = false;
            wc.aimHeld = true; pc.aiming = true; yield return new WaitForSeconds(0.7f); Board(20f); yield return null; yield return Shot($"tpsaim_{tag}_{gun}_{side}_ads.png");
            wc.aimHeld = false; pc.aiming = false;
            wc.W.mag = wc.W.magSize;
        }
        if (gun == "rpg")
            foreach (var side in new[] { "right", "left" })
            {
                wc.W.mag = wc.W.magSize; { float tr = Time.time; while (wc.Reloading && Time.time - tr < 8f) yield return null; }
                foreach (var pz in new[] { 0f, 25f, -25f })
                {
                wc.supportShoulder = side == "left"; rig.pitch = pz; wc.aimHeld = true; pc.aiming = true; yield return new WaitForSeconds(0.9f);
                yield return new WaitForEndOfFrame();
                { var g6 = Held(); if (g6) { var cl6 = Clearance(pc.gameObject, g6, LauncherR, -0.61f, -0.16f); L($"[rpg contact] {side} pitch {pz:+0;-0}: the underside {cl6.body * 1000f:F1} mm over him ({cl6.who}), {cl6.head * 100f:F1} cm off his head; the bore {wc.rpgLiftNow * 100f:F1} cm over the joint; shelf {PlayerBodyPose.ShelfN}/{PlayerBodyPose.ShelfPts:F0} points under it, last step {PlayerBodyPose.ShelfDelta * 1000f:F1} mm, run {Time.frameCount - PlayerBodyPose.ShelfFrame} frames ago [{PlayerBodyPose.ShelfWhy}; {PlayerBodyPose.RpgWhy}]; the head {PlayerBodyPose.HeadClear * 100f:F1} cm by the hold's own count, pushed out {wc.rpgOutNow * 100f:F1} cm"); } }
                if (PlayerBodyPose.ShelfDbgR && PlayerBodyPose.ShelfDbgIdx >= 0)
                {
                    var sr = PlayerBodyPose.ShelfDbgR; var bm = new Mesh(); sr.BakeMesh(bm, true); var bv = bm.vertices[PlayerBodyPose.ShelfDbgIdx];
                    var bw = sr.transform.localToWorldMatrix.MultiplyPoint3x4(bv); Destroy(bm);
                    { var sm = sr.sharedMesh; var sb = new System.Text.StringBuilder(); var dv = new Vector3[sm.vertexCount];
                      for (int b = 0; b < sm.blendShapeCount; b++) { int fr = sm.GetBlendShapeFrameCount(b) - 1; sm.GetBlendShapeFrameVertices(b, fr, dv, null, null);
                        sb.Append($" {sm.GetBlendShapeName(b).Split('|')[0]} w{sr.GetBlendShapeWeight(b):F1} frame {sm.GetBlendShapeFrameWeight(b, fr):F1} frames {fr + 1} d{dv[PlayerBodyPose.ShelfDbgIdx] * 100f};"); }
                      var bm2 = new Mesh(); var keep = new float[sm.blendShapeCount]; for (int b = 0; b < keep.Length; b++) { keep[b] = sr.GetBlendShapeWeight(b); sr.SetBlendShapeWeight(b, 0); }
                      sr.BakeMesh(bm2, true); var b0 = sr.transform.localToWorldMatrix.MultiplyPoint3x4(bm2.vertices[PlayerBodyPose.ShelfDbgIdx]); Destroy(bm2);
                      for (int b = 0; b < keep.Length; b++) sr.SetBlendShapeWeight(b, keep[b]);
                      L($"[shelf check] shapes at the vertex:{sb}; baked with no shapes at {b0} ({(bw - b0) * 100f} cm from with them)"); }
                    L($"[shelf check] {sr.name} ({sr.sharedMesh.vertexCount} vertices, {sr.sharedMesh.blendShapeCount} shapes, lossy scale {sr.transform.lossyScale.x:F3}, root bone {(sr.rootBone ? sr.rootBone.name : "-")}): vertex {PlayerBodyPose.ShelfDbgIdx} skinned by the shelf at {PlayerBodyPose.ShelfDbgPos}, baked at {bw}: {(bw - PlayerBodyPose.ShelfDbgPos) * 100f} cm apart");
                }
                if (pz != 0f) { CloseUps($"tpsaim_{tag}_rpg_{side}_p{pz:+0;-0}", side == "left", false); yield return Shot($"tpsaim_{tag}_rpg_{side}_p{pz:+0;-0}_game.png"); wc.aimHeld = false; pc.aiming = false; continue; }
                var g = Held(); if (g) { RpgClearance(pc.gameObject, g); L($"[rpg close-ups] {side}: {RpgClearInfo}"); }
                { var L3 = wc.GunFor(3); var an3 = pc.GetComponentInChildren<Animator>();
                  if (L3 && an3) { var gR = GunFactory.Find(L3, "GripR"); var gL = GunFactory.Find(L3, "GripL"); var hR = an3.GetBoneTransform(HumanBodyBones.RightHand); var hL = an3.GetBoneTransform(HumanBodyBones.LeftHand);
                    L($"[rpg close-ups] {side}: held {(g ? g.name : "none")} / the launcher {L3.name} active {L3.gameObject.activeInHierarchy}; gaps L {PlayerBodyPose.RpgGapL * 100f:F1} R {PlayerBodyPose.RpgGapR * 100f:F1} cm [{PlayerBodyPose.RpgWhy}]; " +
                      $"right hand {Vector3.Distance(hR.position, gR.position) * 100f:F1} / {Vector3.Distance(hR.position, gL.position) * 100f:F1} cm from GripR / GripL, left hand {Vector3.Distance(hL.position, gR.position) * 100f:F1} / {Vector3.Distance(hL.position, gL.position) * 100f:F1}; posed {wc.LauncherPosed}, left {wc.LauncherLeft}"); } }
                L($"[rpg close-ups] {side}: {ShoulderProfile(side == "left")}");
                L($"[rpg close-ups] {side}: {AlongTube()}");
                { var an4 = pc.GetComponentInChildren<Animator>(); var cl = an4.GetBoneTransform(side == "left" ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder); var ch = an4.GetBoneTransform(HumanBodyBones.UpperChest) ?? an4.GetBoneTransform(HumanBodyBones.Chest);
                  var ua4 = an4.GetBoneTransform(side == "left" ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                  L($"[rpg close-ups] {side}: the collarbone {Quaternion.Angle(ch.rotation * Quaternion.Inverse(ch.rotation), cl.rotation * Quaternion.Inverse(ch.rotation)):F0} deg off the chest; the upper arm's joint {Vector3.Dot(ua4.position - ch.position, Vector3.up) * 100f:F1} cm over the chest bone, the arm {Vector3.Angle(ua4.up, Vector3.down):F0} deg from hanging; HeroShoulder on {HeroShoulder.On}: {HeroShoulder.Info}"); }
                CloseUps($"tpsaim_{tag}_rpg_{side}", side == "left", true); yield return Shot($"tpsaim_{tag}_rpg_{side}_p0_game.png");
                wc.aimHeld = false; pc.aiming = false;
                }
                // the reload, keyframe by keyframe (time stopped at each), from this shoulder
                yield return ReloadKeys(side);
            }
        if (gun == "rpg") yield return ReloadCancel();
        wc.supportShoulder = false; yield return new WaitForSeconds(0.4f);
    }

    // the top of him across the shoulder that carries it: in 2 cm strips from the neck out past the joint, the highest point of
    // his body and kit (not his head) within 25 cm before and behind the joint - the shelf the tube is laid on
    // what of his body lies along the tube in front of the grips (the long strip of shirt under it in the close-ups): the
    // vertices within 12 cm of the bore from the trigger grip forward, by the bone that carries the most of each
    string AlongTube()
    {
        var L = wc.GunFor(3); if (!L) return ""; var cnt = new Dictionary<string, int>(); var mesh = new Mesh(); float sc = L.lossyScale.x; int n = 0; float far = -9f;
        foreach (var r in pc.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!r.enabled || r.name.StartsWith("Head ") || !r.sharedMesh || r.transform.IsChildOf(L)) continue;
            r.BakeMesh(mesh, true); var m = r.transform.localToWorldMatrix; var vs = mesh.vertices; var bw = r.sharedMesh.boneWeights; var bn = r.bones;
            for (int i = 0; i < vs.Length; i++)
            {
                var lp = L.InverseTransformPoint(m.MultiplyPoint3x4(vs[i])); if (lp.z < 0.02f || new Vector2(lp.x, lp.y).magnitude * sc > 0.12f) continue;
                n++; far = Mathf.Max(far, lp.z);
                string k = r.name + (bw.Length == vs.Length ? "/" + (bn[bw[i].boneIndex0] ? bn[bw[i].boneIndex0].name : "?") + (bw[i].weight1 > 0.05f && bn[bw[i].boneIndex1] ? "+" + bn[bw[i].boneIndex1].name : "") : "");
                cnt[k] = cnt.TryGetValue(k, out var c) ? c + 1 : 1;
            }
        }
        Destroy(mesh);
        // and every other renderer in the world whose bounds reach the tube's line in front of his shoulder
        var near = new List<string>(); var a0 = L.TransformPoint(new Vector3(0, 0, -0.3f)); var a1 = L.TransformPoint(new Vector3(0, 0, 0.6f));
        foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy || r is ParticleSystemRenderer) continue;
            var c = r.bounds.ClosestPoint(Vector3.Lerp(a0, a1, 0.5f)); var seg = a1 - a0; float tt = Mathf.Clamp01(Vector3.Dot(c - a0, seg) / seg.sqrMagnitude);
            if (Vector3.Distance(c, a0 + seg * tt) > 0.08f || r.bounds.size.magnitude > 4f) continue;
            near.Add($"{r.name} ({(r.transform.parent ? r.transform.parent.name : "-")}, {(r.sharedMaterial ? r.sharedMaterial.name : "-")}, {r.bounds.size.x:F2}x{r.bounds.size.y:F2}x{r.bounds.size.z:F2})");
        }
        return $"[near the tube: {string.Join("; ", near.Take(30))}] {n} vertices of him within 12 cm of the bore in front of the trigger grip, out to {far:F2} m along it: " + string.Join(", ", cnt.OrderByDescending(kv => kv.Value).Take(8).Select(kv => $"{kv.Key} {kv.Value}"));
    }

    string ShoulderProfile(bool left)
    {
        var an = pc.GetComponentInChildren<Animator>(); var ua = an ? an.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm) : null; if (!ua) return "";
        var t = pc.transform; var outw = t.right * (left ? -1f : 1f); var top = new float[14]; var who = new string[14]; for (int i = 0; i < 14; i++) top[i] = -9f;
        var grid = new float[10, 7]; for (int i = 0; i < 10; i++) for (int j = 0; j < 7; j++) grid[i, j] = -9f;
        var mesh = new Mesh();
        foreach (var r in pc.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!r.enabled || r.name.StartsWith("Head ") || !r.sharedMesh || r.GetComponent<HeroShoulder>() == null && r.name != "Ch15") continue;
            r.BakeMesh(mesh, true); var m = r.transform.localToWorldMatrix; var vs = mesh.vertices; var bw = r.sharedMesh.boneWeights; var bn = r.bones;
            for (int i = 0; i < vs.Length; i++)
            {
                var d = m.MultiplyPoint3x4(vs[i]) - ua.position; float f = Vector3.Dot(d, t.forward); if (f < -0.25f || f > 0.25f) continue;
                int b = Mathf.FloorToInt((Vector3.Dot(d, outw) + 0.20f) / 0.02f); if (b < 0 || b >= 14) continue;
                float h = Vector3.Dot(d, Vector3.up); if (h > top[b]) { top[b] = h; who[b] = bw.Length == vs.Length && bn[bw[i].boneIndex0] ? bn[bw[i].boneIndex0].name.Replace("mixamorig:", "") + $"@{f * 100f:+0;-0}" : "?"; }
                int fb = Mathf.FloorToInt((f + 0.25f) / 0.05f), lb = b / 2; if (fb >= 0 && fb < 10 && lb < 7) grid[fb, lb] = Mathf.Max(grid[fb, lb], h);
            }
        }
        Destroy(mesh);
        var sb = new System.Text.StringBuilder("the top of him (cm over the joint) by cm out from it:");
        for (int i = 0; i < 14; i++) sb.Append($" {i * 2 - 20:+0;-0}:{(top[i] > -8f ? (top[i] * 100f).ToString("F1") + "(" + who[i] + ")" : "-")}");
        sb.Append("\n      height over the joint, rows 5 cm strips from 25 cm behind it to 25 in front, columns 4 cm strips from 20 cm in to 8 out:");
        for (int i = 0; i < 10; i++) { sb.Append($"\n      {i * 5 - 25:+0;-0}:"); for (int j = 0; j < 7; j++) sb.Append(grid[i, j] > -8f ? $" {grid[i, j] * 100f,5:F1}" : "     -"); }
        var hd = an.GetBoneTransform(HumanBodyBones.Head); if (hd) sb.Append($"; the head's centre {Vector3.Dot(hd.position - ua.position, outw) * 100f:F1} cm out, {Vector3.Dot(hd.position - ua.position, Vector3.up) * 100f:F1} up");
        return sb.ToString();
    }

    int reloadFails; string reloadInfo = "";
    // the launcher loaded from the pack at the muzzle: at six points of it time is stopped, and the launcher, the round in his
    // hand and the pack are measured against him and photographed (his side, from behind over the shoulder, the front)
    IEnumerator ReloadKeys(string side)
    {
        rig.pitch = 0f; wc.aimHeld = false; pc.aiming = false;
        wc.W.mag = 0; if (wc.W.reserve < 1) wc.W.reserve = 2; yield return null; int packBefore = PackShown();
        float t0 = Time.time; while (!wc.Reloading && Time.time - t0 < 3f) yield return null;
        if (!wc.Reloading) { L($"[reload] {side}: did not start"); reloadFails++; yield break; }
        WeaponController.RpgSndLog = "";
        { var pf = PackFit(); L($"[pack fit] {side}: the pack's back face {pf.nearest * 1000f:F1} mm off his back at the nearest ({pf.into} of {pf.cells} cells into him), {pf.middle * 1000f:F1} mm at its middle{(pf.into > 0 ? " - into him at (across, from its top) " + PackIntoWhere : "")}; hanging {WeaponController.PackHangNow:F1} deg; {WeaponController.PackFitInfo}"); if (pf.into > 0 || pf.nearest < -0.002f) reloadFails++; }
        L($"[reload] {side}: started, {wc.ReloadDuration:F2} s; the rifle's clip on his arms: {(pc.ArmsBusy ? "YES" : "no")}; {packBefore} rounds on his back");
        foreach (var ku in new[] { 0.15f, 0.36f, 0.50f, 0.65f, 0.78f, 0.98f })
        {
            while (wc.Reloading && wc.ReloadU < ku) yield return null;
            if (!wc.Reloading) break;
            Time.timeScale = 0f; yield return null; yield return new WaitForEndOfFrame();
            var Lr = wc.GunFor(3); var prop = pc.transform.Find("Round in hand");
            var cl = Clearance(pc.gameObject, Lr, LauncherR, -0.61f, 0.35f);
            string ps = "";
            bool propOn = prop && prop.gameObject.activeInHierarchy;
            if (propOn) { var cp = Clearance(pc.gameObject, prop, RoundR, -0.5f, 0.374f); ps = $"the round in his hand {cp.body * 100f:F1} cm clear of him, {cp.head * 100f:F1} of his head, {cp.pack * 100f:F1} of the pack ({cp.who}); "; if (ku > 0.4f && (cp.body < -0.005f || cp.pack < -0.005f) || cp.head < 0f) reloadFails++; }          // (at the grab the round is still where the pack holds it)          // (at the grab the round is still in its pocket)
            bool clip = pc.ArmsBusy; if (clip) reloadFails++;
            if (cl.body < -0.005f || cl.head < 0f || cl.pack < -0.005f) reloadFails++;
            L($"[reload] {side} u {wc.ReloadU:F2} ({PlayerBodyPose.RpgReloadPhase}): the launcher {cl.body * 100f:F1} cm clear of him ({cl.who}), {cl.head * 100f:F1} of his head, {cl.pack * 100f:F1} of the pack; " + ps +
              $"round in hand {(propOn ? "yes" : "no")}, on his back {PackShown()}, in the tube {(TubeRound() ? "yes" : "no")}; the support hand {PlayerBodyPose.RpgPropHandGap * 100f:F1} cm off its mark, the firing hand {PlayerBodyPose.RpgGapR * 100f:F1} cm off its grip; rifle clip {(clip ? "YES" : "no")}");
            L($"[reload] {side} u {wc.ReloadU:F2} anatomy: {Anatomy()}; {PlayerBodyPose.RpgHandOff}");
            CloseUps($"tpsaim_{tag}_reload_{side}_u{Mathf.RoundToInt(ku * 100):00}", side == "left", false);
            yield return Shot($"tpsaim_{tag}_reload_{side}_u{Mathf.RoundToInt(ku * 100):00}_game.png");
            Time.timeScale = 1f; yield return null;
        }
        t0 = Time.time; while (wc.Reloading && Time.time - t0 < 6f) yield return null;
        yield return new WaitForSeconds(0.3f);
        L($"[reload] {side}: the sounds - {WeaponController.RpgSndLog}");
        L($"[reload] {side}: done - {wc.W.mag} in the tube, {PackShown()} on his back (reserve {wc.W.reserve}), round in hand {(pc.transform.Find("Round in hand") && pc.transform.Find("Round in hand").gameObject.activeInHierarchy ? "LEFT IN THE AIR" : "none")}");
    }
    IEnumerator ReloadCancel()
    {
        wc.supportShoulder = false; wc.W.mag = 0; if (wc.W.reserve < 1) wc.W.reserve = 2; yield return new WaitForSeconds(0.2f);
        float t0 = Time.time; while (!wc.Reloading && Time.time - t0 < 3f) yield return null;
        while (wc.Reloading && wc.ReloadU < 0.5f) yield return null;
        int res = wc.W.reserve; var rpgW = wc.W; wc.SelectSlot(0); yield return null; yield return null; yield return new WaitForSeconds(0.1f);
        var prop = pc.transform.Find("Round in hand"); bool air = prop && prop.gameObject.activeInHierarchy;
        if (air) reloadFails++;
        L($"[reload cancel] at u 0.5 the rifle drawn: round in hand {(air ? "LEFT IN THE AIR" : "gone")}, reloading {wc.Reloading}, the launcher's reserve {res} -> {rpgW.reserve} (none spent)"); if (rpgW.reserve != res) reloadFails++;
        wc.SelectSlot(4); yield return new WaitForSeconds(1.4f);
        L($"[reload cancel] back on the launcher: {PackShown()} rounds on his back for a reserve of {wc.W.reserve}; reloading {wc.Reloading}");
        t0 = Time.time; while (wc.Reloading && Time.time - t0 < 6f) yield return null;
        // crouched: the same keyframes on one knee
        pc.crouch = true; yield return new WaitForSeconds(1.0f);
        yield return ReloadKeys("crouched");
        pc.crouch = false; yield return new WaitForSeconds(0.8f);
        // first person: the view model's loading on the same beats and the same sounds; no round in the body's hand
        wc.SetView(true); yield return new WaitForSeconds(0.5f);
        wc.W.mag = 0; if (wc.W.reserve < 1) wc.W.reserve = 2; WeaponController.RpgSndLog = "";
        t0 = Time.time; while (!wc.Reloading && Time.time - t0 < 3f) yield return null;
        bool fpProp = false; int fpPack0 = PackShown();
        while (wc.Reloading) { var pr = pc.transform.Find("Round in hand"); if (pr && pr.gameObject.activeInHierarchy) fpProp = true; yield return null; }
        L($"[reload first person] the sounds - {WeaponController.RpgSndLog}; the body's round in hand {(fpProp ? "SHOWN" : "never")}; in the tube {wc.W.mag}, reserve {wc.W.reserve}");
        if (fpProp || wc.W.mag != 1) reloadFails++;
        // the view changed in the middle: third person at u 0.5, then first person
        wc.SetView(false); yield return new WaitForSeconds(0.5f);
        wc.W.mag = 0; if (wc.W.reserve < 1) wc.W.reserve = 2;
        t0 = Time.time; while (!wc.Reloading && Time.time - t0 < 3f) yield return null;
        while (wc.Reloading && wc.ReloadU < 0.5f) yield return null;
        wc.SetView(true); yield return null; yield return null;
        { var pr = pc.transform.Find("Round in hand"); bool air2 = pr && pr.gameObject.activeInHierarchy; if (air2) reloadFails++;
          L($"[reload cancel] third to first person at u {wc.ReloadU:F2}: the body's round in hand {(air2 ? "LEFT IN THE AIR" : "gone")}, reloading {wc.Reloading}"); }
        t0 = Time.time; while (wc.Reloading && Time.time - t0 < 6f) yield return null;
        wc.SetView(false); yield return new WaitForSeconds(0.3f);
        L($"RELOAD: {(reloadFails + anatomyFails == 0 ? "PASS" : "FAIL")} - {reloadFails} faults over the keyframes and the cancel, {anatomyFails} arms past what a shoulder does or across his back");
    }
    // the pack on his back: in 2.5 cm cells across it, its back face against the highest of his back and carrier under it
    // (arms and hands left out) - the nearest (negative: into him), the typical gap at its middle, cells into him
    (float nearest, float middle, int into, int cells) PackFit()
    {
        var packT = pc.transform.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "RPG pack");
        if (!packT || !packT.gameObject.activeInHierarchy) return (9f, 9f, 0, 0);
        Vector3 Rt = pc.transform.right, U = pc.transform.up, Bk = -pc.transform.forward, o = packT.position;
        var back = new Dictionary<(int, int), float>(); var front = new Dictionary<(int, int), float>(); var mesh = new Mesh();
        (int, int) Key(Vector3 w) => (Mathf.FloorToInt(Vector3.Dot(w, Rt) / 0.025f), Mathf.FloorToInt(Vector3.Dot(w, U) / 0.025f));
        foreach (var r in pc.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!r.sharedMesh || r.name.StartsWith("Head ") || r.name.StartsWith("Sling") || r.transform.IsChildOf(packT)) continue;
            r.BakeMesh(mesh, true); var m = r.transform.localToWorldMatrix; var vs = mesh.vertices; var bw = r.sharedMesh.boneWeights; var bn = r.bones;
            for (int i = 0; i < vs.Length; i++)
            {
                if (bw.Length == vs.Length && bn.Length > bw[i].boneIndex0 && bn[bw[i].boneIndex0]) { var nm = bn[bw[i].boneIndex0].name; if (nm.Contains("Arm") || nm.Contains("Hand")) continue; }
                var w = m.MultiplyPoint3x4(vs[i]) - o; var k = Key(w); float d = Vector3.Dot(w, Bk); if (!back.TryGetValue(k, out var was) || d > was) back[k] = d;
            }
        }
        Object.Destroy(mesh);
        foreach (var mf in packT.GetComponentsInChildren<MeshFilter>())
        {
            if (!mf.sharedMesh || !mf.sharedMesh.isReadable || !mf.gameObject.activeInHierarchy || mf.name.StartsWith("Strap")) continue; var vs = mf.sharedMesh.vertices;
            for (int i = 0; i < vs.Length; i += 2) { var w = mf.transform.TransformPoint(vs[i]) - o; var k = Key(w); float d = Vector3.Dot(w, Bk); if (!front.TryGetValue(k, out var was) || d < was) front[k] = d; }
        }
        float nearest = 9f; int into = 0, cells = 0; var mids = new List<float>();
        int yMax = -999, yMin = 999; foreach (var kv in front) { yMax = Mathf.Max(yMax, kv.Key.Item2); yMin = Mathf.Min(yMin, kv.Key.Item2); }
        PackIntoWhere = "";
        foreach (var kv in front) if (back.TryGetValue(kv.Key, out var b)) { float gap = kv.Value - b; nearest = Mathf.Min(nearest, gap); cells++; if (gap < -0.002f) { into++; PackIntoWhere += $"({kv.Key.Item1 * 2.5f:F0},{(yMax - kv.Key.Item2) * 2.5f:F0} cm down) "; } if (Mathf.Abs(kv.Key.Item1) <= 4) mids.Add(gap); }
        mids.Sort();
        return (nearest, mids.Count > 0 ? mids[mids.Count / 2] : 9f, into, cells);
    }
    string Anatomy()
    {
        var an = pc.GetComponentInChildren<Animator>(); var ch = an.GetBoneTransform(HumanBodyBones.Chest);
        Vector3 rgt = pc.transform.right, fw = pc.transform.forward, up = pc.transform.up;
        string One(bool left)
        {
            var ua = an.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm); var la = an.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm); var hd = an.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            float elbow = Vector3.Angle(ua.position - la.position, hd.position - la.position);
            var d = (la.position - ua.position).normalized; float raised = Vector3.Angle(d, -up);
            float ext = Mathf.Atan2(Vector3.Dot(d, -fw), Mathf.Max(1e-3f, Vector3.Dot(d, -up))) * Mathf.Rad2Deg;          // (the arm back behind him while it hangs)
            float across = Vector3.Dot(hd.position - ch.position, rgt) * (left ? 1f : -1f), behind = -Vector3.Dot(hd.position - ch.position, fw);
            bool crossed = behind > 0.08f && across > 0.02f, broken = elbow < 25f || (Vector3.Dot(d, up) < 0.3f && ext > 60f);
            if (crossed || broken) anatomyFails++;
            return $"{(left ? "left" : "right")} elbow {elbow:F0} deg, the upper arm {raised:F0} deg up{(ext > 0 && Vector3.Dot(d, up) < 0.3f ? $" and {ext:F0} back" : "")}, the hand {behind * 100f:F0} cm behind his chest{(crossed ? " ACROSS HIS BACK" : "")}{(broken ? " - PAST WHAT A SHOULDER DOES" : "")}";
        }
        return One(true) + "; " + One(false);
    }
    int anatomyFails; static string PackIntoWhere = "";
    int PackShown() { int n = 0; foreach (var t in pc.GetComponentsInChildren<Transform>(false)) if (t.name.StartsWith("RocketSlot_") || t.name.StartsWith("Spare round")) n++; return n; }
    bool TubeRound() { var L = wc.GunFor(3); var r = L ? GunFactory.Find(L, "Rocket") : null; return r && r.gameObject.activeInHierarchy; }

    // three looks at the shoulder that carries the launcher - from his side, from behind over it, from the front at 45 deg -
    // through a camera of the probe's own, 50 deg, 1.3 m off (the game's own camera stays where it is)
    void CloseUps(string stem, bool left, bool bare = true)
    {
        var an = pc.GetComponentInChildren<Animator>(); var ua = an ? an.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm) : null; if (!ua) return;
        var t = pc.transform; float sd = left ? -1f : 1f; var at = ua.position + Vector3.up * 0.06f + t.forward * 0.12f;
        var go = new GameObject("RpgCloseUp"); var c = go.AddComponent<Camera>(); c.CopyFrom(cam); c.fieldOfView = 50f; c.nearClipPlane = 0.02f;
        var rt = new RenderTexture(1600, 900, 24); c.targetTexture = rt; var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false);
        foreach (var (nm, way) in new[] { ("side", t.right * sd), ("back", -t.forward * 0.85f + t.right * sd * 0.35f + Vector3.up * 0.35f), ("front", t.forward * 0.7f + t.right * sd * 0.7f + Vector3.up * 0.05f) })
        {
            go.transform.position = at + way.normalized * 1.3f; go.transform.rotation = Quaternion.LookRotation(at - go.transform.position);
            c.Render(); RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply(); RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(dir, $"{stem}_{nm}.png"), tex.EncodeToPNG());
        }
        // and the same shoulder with the launcher (and its sling) not drawn: what he is under it
        if (!bare) { c.targetTexture = null; Destroy(rt); Destroy(tex); Destroy(go); return; }
        var hide = new List<Renderer>(); var L5 = wc.GunFor(3);
        foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None)) if (r.enabled && (L5 && r.transform.IsChildOf(L5) || r.name.StartsWith("Sling"))) { r.enabled = false; hide.Add(r); }
        foreach (var (nm, way) in new[] { ("side_bare", t.right * sd), ("front_bare", t.forward * 0.7f + t.right * sd * 0.7f + Vector3.up * 0.05f), ("top_bare", t.right * sd * 0.3f + Vector3.up * 1f - t.forward * 0.2f) })
        {
            go.transform.position = at + way.normalized * 1.0f; go.transform.rotation = Quaternion.LookRotation(at - go.transform.position, nm == "top_bare" ? t.forward : Vector3.up);
            c.Render(); RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply(); RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(dir, $"{stem}_{nm}.png"), tex.EncodeToPNG());
        }
        foreach (var r in hide) r.enabled = true;
        c.targetTexture = null; Destroy(rt); Destroy(tex); Destroy(go);
    }

    IEnumerator Start()
    {
        var args = System.Environment.GetCommandLineArgs(); int ti = System.Array.IndexOf(args, "-aimtag"); if (ti >= 0 && ti + 1 < args.Length) tag = args[ti + 1];
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, $"tpsaim_{tag}_*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, $"tpsaim_{tag}.log"));
        Application.logMessageReceived += OnLog;
        yield return new WaitForSecondsRealtime(1.5f);
        Loc.Set(Loc.Lang.Arabic); HeroRoster.Unrestricted = true; PlayerBodyPose.InfoWanted = true;
        float Arg(string k, float d) { int i = System.Array.IndexOf(args, k); return i >= 0 && i + 1 < args.Length && float.TryParse(args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : d; }
        if (args.Contains("-noshoulderfix")) HeroShoulder.On = false;
        WeaponController.RpgLift = Arg("-rpglift", WeaponController.RpgLift); WeaponController.RpgIn = Arg("-rpgin", WeaponController.RpgIn); WeaponController.RpgEar = Arg("-rpgear", WeaponController.RpgEar); PlayerBodyPose.RpgSwU = Arg("-swu", PlayerBodyPose.RpgSwU); PlayerBodyPose.RpgSwF = Arg("-swf", PlayerBodyPose.RpgSwF); PlayerBodyPose.RpgSwO = Arg("-swo", PlayerBodyPose.RpgSwO); PlayerBodyPose.RpgPoleSide = Arg("-pole", PlayerBodyPose.RpgPoleSide); PlayerBodyPose.RpgLoadO = Arg("-ldo", PlayerBodyPose.RpgLoadO); PlayerBodyPose.RpgLoadU = Arg("-ldu", PlayerBodyPose.RpgLoadU); PlayerBodyPose.RpgLoadF = Arg("-ldf", PlayerBodyPose.RpgLoadF); PlayerBodyPose.RpgRise = Arg("-rise", PlayerBodyPose.RpgRise); PlayerBodyPose.RpgGripDown = Arg("-gripdown", PlayerBodyPose.RpgGripDown);
        L($"[rpg] the bore {WeaponController.RpgLift * 100f:F1} cm over the upper arm's joint, {WeaponController.RpgIn * 100f:F1} cm in from it, {WeaponController.RpgEar * 100f:F1} cm off the ear");
        GameStart.DeployForTest(HeroRoster.MissionMode.VerticalSlice, 6);
        yield return new WaitForSeconds(3f);
        pc = FindFirstObjectByType<PlayerController>(); if (!pc) { L("no player"); Finish(); yield break; }
        var ph = pc.GetComponent<PlayerHealth>(); if (ph) ph.invulnerable = true;
        bool shots = args.Contains("-aimshots");
        if (!shots) foreach (var e in EnemyAI.All.ToList()) if (e) Destroy(e.gameObject);        // (taken away, not switched off: a switched-off man had the game start coroutines on him - 5 console errors)
        foreach (var m in FindObjectsByType<SquadMateAI>(FindObjectsSortMode.None)) m.gameObject.SetActive(false);
        wc = pc.GetComponent<WeaponController>(); rig = FindFirstObjectByType<ThirdPersonCamera>(); cam = rig.GetComponent<Camera>(); anim = pc.GetComponentInChildren<Animator>();
        pc.externalInput = true; wc.externalInput = true; rig.externalInput = true;
        wc.ApplyLoadout(); wc.SetView(false); wc.SelectSlot(0); rig.pitch = 0f;
        wallMat = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(r => r.sharedMaterial && r.sharedMaterial.shader && r.sharedMaterial.shader.name == "Universal Render Pipeline/Lit" && (!r.sharedMaterial.HasProperty("_Surface") || r.sharedMaterial.GetFloat("_Surface") < 0.5f) && r.sharedMaterial.renderQueue < 2450 && !r.transform.IsChildOf(pc.transform)).Select(r => r.sharedMaterial).FirstOrDefault();
        board = GameObject.CreatePrimitive(PrimitiveType.Cube); board.name = "aim probe board"; if (wallMat) board.GetComponent<Renderer>().sharedMaterial = wallMat;
        // (out over the open: turned to the longest clear line from where he stands)
        float best = 0, bestYaw = rig.yaw;
        for (int a = 0; a < 360; a += 15) { var dd = Quaternion.Euler(0, a, 0) * Vector3.forward; float far = Physics.Raycast(pc.transform.position + Vector3.up * 1.5f, dd, out var hh, 200f) ? hh.distance : 200f; if (far > best) { best = far; bestYaw = a; } }
        rig.yaw = bestYaw; pc.yaw = bestYaw; yield return new WaitForSeconds(2f);
        L($"screen {Screen.width}x{Screen.height}; facing {bestYaw:F0} deg, {best:F0} m clear");

        if (shots) { yield return Pictures(); Finish(); yield break; }
        var guns = new List<(string, System.Action, int)>();
        foreach (var (rifle, nm) in new[] { (GunFactory.RifleAk47, "ak47"), (GunFactory.RifleAk74, "ak74"), (GunFactory.RifleAk12, "ak12"), (GunFactory.RifleAk103B, "ak103b"), (GunFactory.RifleAk103G, "ak103g"), (GunFactory.RifleM4a1, "m4a1"), (GunFactory.RifleHk416, "hk416"), (GunFactory.RifleHk417, "hk417"), (GunFactory.RifleScarH, "scarh"), (GunFactory.RifleHk437, "hk437"), (GunFactory.RifleFamas, "famas"), (GunFactory.RifleG36k, "g36k") })
            if (GunFactory.RifleInstalled(rifle)) guns.Add((nm, () => { HeroRoster.Rifle = rifle; }, 0));
        guns.Add(("pkm", () => { HeroRoster.MachineGun = 0; }, 3));
        guns.Add(("m249", () => { HeroRoster.MachineGun = 1; }, 3));
        guns.Add(("svd", () => { }, 1));
        guns.Add(("rpg", () => { }, 4));
        var only = System.Array.IndexOf(args, "-aimguns"); var want = only >= 0 && only + 1 < args.Length ? args[only + 1].Split(',') : null;
        foreach (var (nm, set, slot) in guns)
        {
            if (want != null && !want.Contains(nm)) continue;
            set(); wc.ApplyLoadout(); yield return new WaitForSeconds(0.5f);
            yield return Gun(nm, slot);
        }
        // the owner's case: the M249 drawn as the second gun after the rifle was carried from the left shoulder (the gun put away
        // while the pose had it eased kept that place in the hand)
        HeroRoster.Rifle = GunFactory.RifleAk47; HeroRoster.MachineGun = 1; wc.ApplyLoadout(); wc.SelectSlot(0); yield return new WaitForSeconds(1.2f);
        wc.supportShoulder = true; yield return new WaitForSeconds(1.0f);
        wc.SelectSlot(3); yield return new WaitForSeconds(1.4f); wc.SelectSlot(0); yield return new WaitForSeconds(1.4f);
        wc.supportShoulder = false; yield return new WaitForSeconds(1.0f);
        wc.SelectSlot(3); yield return new WaitForSeconds(1.4f);
        L($"[second gun] the M249 drawn after the left shoulder: the hold had drifted {PlayerBodyPose.HoldDriftMax:F1} deg at most (put back each frame)");
        foreach (var st in new[] { "ready", "ads", "fire" }) yield return M("m249", "right", st, 0f, 20f);
        { var sl = pc.GetComponent<Slings>(); var bg = pc.GetComponent<BodyGear>();
          L($"[sling] the M249 in his hands, on the sights: the rifle on his back {(bg ? (bg.Where[0] == BodyGear.BackFirst ? "over the RIGHT shoulder" : bg.Where[0] == BodyGear.BackSecond ? "over the left shoulder" : "where " + bg.Where[0]) : "?")}; straps {(sl ? sl.Clearance() : "none")}");
          wc.aimHeld = true; pc.aiming = true; yield return new WaitForSeconds(0.7f); rig.pitch = 0f; yield return Shot($"tpsaim_{tag}_second_gun_sling.png"); wc.aimHeld = false; pc.aiming = false; }
        // steep: the gun stays in the shoulder and the support hand on it, 50 deg up and down
        foreach (var p2 in new[] { 50f, -50f }) foreach (var sd in new[] { "right", "left" }) { wc.supportShoulder = sd == "left"; yield return new WaitForSeconds(0.5f); yield return M("m249", sd, "ads", p2, 20f); }
        wc.supportShoulder = false;
        // standing still, the eyes 40 deg off his feet, the M249: the body turns to the aim?
        HeroRoster.MachineGun = 1; wc.ApplyLoadout(); wc.SelectSlot(3); yield return new WaitForSeconds(1.4f);
        float feet = pc.transform.eulerAngles.y; rig.yaw = feet + 40f; yield return new WaitForSeconds(0.25f);
        L($"[turn] the eyes 40 deg right of the feet, still, at ease: 0.25 s later the feet {Mathf.DeltaAngle(pc.transform.eulerAngles.y, rig.yaw):+0;-0} deg off the eyes");
        wc.aimHeld = true; yield return new WaitForSeconds(0.35f);
        L($"[turn] then on the sights: 0.35 s later the feet {Mathf.DeltaAngle(pc.transform.eulerAngles.y, rig.yaw):+0;-0} deg off the eyes"); wc.aimHeld = false;
        rig.yaw = pc.transform.eulerAngles.y + 40f; yield return new WaitForSeconds(0.3f); wc.fireHeld = true; yield return new WaitForSeconds(0.35f); wc.fireHeld = false;
        L($"[turn] 40 deg again, firing from the hip: 0.35 s later the feet {Mathf.DeltaAngle(pc.transform.eulerAngles.y, rig.yaw):+0;-0} deg off the eyes");
        foreach (var st in new[] { "ready", "ads", "fire" }) yield return M("m249", "right", st, 0f, 20f);
        rig.yaw = feet;

        // the verdict
        var scoped = rows.Count(r => r.scope); rows.RemoveAll(r => r.scope);
        L($"(the SVD on the sights is its scope, in first person - {scoped} rows left out of the third-person gate)");
        var hot = rows.Where(r => r.state != "ready").ToList();
        foreach (var g in rows.Select(r => r.gun).Distinct())
        {
            var gr = rows.Where(r => r.gun == g).ToList(); var gh = gr.Where(r => r.state != "ready").ToList();
            L($"[{g}] on the sights and firing: muzzle off the aim worst {gh.Max(r => r.muzzle):F1} deg (median {Med(gh.Select(r => r.muzzle)):F1}); at the ready worst {gr.Where(r => r.state == "ready").Max(r => r.muzzle):F1}; " +
              $"shot worst {gr.Where(r => r.shot >= 0).Select(r => r.shot).DefaultIfEmpty(-1).Max():F2} deg, {gr.Where(r => r.miss >= 0).Select(r => r.miss).DefaultIfEmpty(-1).Max() * 100f:F1} cm; support hand worst {gh.Where(r => r.support >= 0).Select(r => r.support).DefaultIfEmpty(-1).Max() * 100f:F1} cm (off {gh.Count(r => r.support < 0)}x); butt off the shoulder {gr.Count(r => !r.shoulderOn)}x");
        }
        int fails = hot.Count(r => r.muzzle > 1.5f) + rows.Count(r => r.shot > 1.5f) + hot.Count(r => r.support > 0.015f);
        L($"RIGHT SHOULDER ONLY (a shoulder-fired launcher, the standing rule): {(ruleBad == 0 ? "PASS" : "FAIL")} - {ruleRows - ruleBad}/{ruleRows} third-person rows with the launcher over his right shoulder, the left one asked for in half of them");
        L($"RPG CLEARANCE: {rpgRows - rpgClash}/{rpgRows} third-person rows with the tube's underside 0-6 mm over his shoulder and carrier, the head 2 cm or more off it at the ready and the cheek on it (0-8 mm) on the sights (fired from the ready: 2 cm or more, or the cheek on it); {rpgIn} rows into him; the cheek on it {cheekOk}/{cheekRows} ({cheekMin * 1000f:F1} to {cheekMax * 1000f:F1} mm); the gap {rpgMin * 1000f:F1} to {rpgMax * 1000f:F1} mm");
        L($"VERDICT: {hot.Count(r => r.muzzle <= 1.5f)}/{hot.Count} on the sights or firing within 1.5 deg; shots within 1.5 deg {rows.Count(r => r.shot >= 0 && r.shot <= 1.5f)}/{rows.Count(r => r.shot >= 0)}; support hand within 1.5 cm {hot.Count(r => r.support >= 0 && r.support <= 0.015f)}/{hot.Count(r => r.support >= 0)}; {fails} failures; console {exceptions} exceptions, {errors} errors");
        Finish();
    }
    // -aimshots: the pictures of the brief - each gun on a man on the Corniche, on the sights and firing, from either shoulder;
    // up at a rooftop and down at a man close and low. The man is held where he stands (his AI off) so each gun sees the same.
    // THE TUBE CLEAR OF HIM (owner, 11 Dec 2026: "zero penetration of the shoulder, the carrier or the head"): every renderer
    // of his - body, kit, head - baked as he stands, each point measured against the tube's own radius along it (the venturi
    // 5 cm, the heat guard 3.95, the tube 3.1-3.55): over the length behind the trigger group for the body and the kit (the
    // hands hold the grips under its front), over the whole length for the head. Negative is inside the tube.
    public static string RpgClearInfo = ""; public static float HeadAbove = 9f;          // (the head over the bore's line: the cheek)
    int ruleRows, ruleBad; int rpgClash, rpgRows, rpgIn, cheekRows, cheekOk; float cheekMin = 9f, cheekMax = -9f; float rpgMin = 9f, rpgMax = -9f;
    // (the hands' own skin - the fingers and palms round the grips - is not "his body" the tube is to clear: they hold it)
    static bool HandBone(BoneWeight[] bw, Transform[] bn, int i, int n)
    {
        if (bw.Length != n) return false; var b = bn.Length > bw[i].boneIndex0 ? bn[bw[i].boneIndex0] : null;
        return b && b.name.Contains("Hand");          // (the palm and every finger: they wrap what they hold)
    }
    // any part of him and his kit (the pack and its rounds) against a body of revolution T (its own z, radius R(z)):
    // the least clearance to his body (not his hands), to his head, to the pack - negative is inside it
    public static (float body, float head, float pack, string who) Clearance(GameObject man, Transform T, System.Func<float, float> R, float z0, float z1)
    {
        float sc = T.lossyScale.x, body = 9f, head = 9f, pack = 9f; string who = ""; var mesh = new Mesh();
        foreach (var r in man.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy || r.transform.IsChildOf(T) || r is ParticleSystemRenderer) continue;
            bool isHead = r.name.StartsWith("Head "), isPack = r.transform.parent && (r.transform.parent.name == "RPG pack" || r.transform.parent.name.StartsWith("Spare round"));
            Vector3[] vs; System.Func<Vector3, Vector3> W; BoneWeight[] bw = null; Transform[] bn = null;
            if (r is SkinnedMeshRenderer smr && smr.sharedMesh) { if (r.name.StartsWith("Sling")) continue; smr.BakeMesh(mesh, true); vs = mesh.vertices; var m = smr.transform.localToWorldMatrix; W = v => m.MultiplyPoint3x4(v); bw = smr.sharedMesh.boneWeights; bn = smr.bones; }
            else if (isPack && r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh && mf.sharedMesh.isReadable) { vs = mf.sharedMesh.vertices; var tr = r.transform; W = v => tr.TransformPoint(v); }
            else continue;
            for (int i = 0; i < vs.Length; i++)
            {
                if (bw != null && !isHead && HandBone(bw, bn, i, vs.Length)) continue;
                var lp = T.InverseTransformPoint(W(vs[i])); if (lp.z < z0 || lp.z > z1) continue;
                float c = (new Vector2(lp.x, lp.y).magnitude - R(lp.z)) * sc;
                if (isHead) head = Mathf.Min(head, c); else if (isPack) pack = Mathf.Min(pack, c);
                else if (c < body) { body = c; who = (bw != null && bw.Length == vs.Length && bn[bw[i].boneIndex0] ? bn[bw[i].boneIndex0].name.Replace("mixamorig:", "") : r.name) + $" at {lp.z:F2}"; }
            }
        }
        Object.Destroy(mesh);
        return (body, head, pack, who);
    }
    static float LauncherR(float z) => PlayerBodyPose.TubeR(z);
    static float RoundR(float z) => z < -0.2f ? 0.019f : z < 0f ? 0.0195f : z < 0.035f ? 0.028f : z < 0.1f ? 0.03f : z < 0.165f ? 0.0425f : 0.025f;

    public static (float body, float head) RpgClearance(GameObject man, Transform L)
    {
        float R(float z) => z < -0.5f ? 0.05f : z < -0.435f ? 0.031f : z < -0.185f ? RpgModel.GuardR : z < -0.16f ? 0.031f : 0.0355f;
        HeadAbove = 9f; float sc = L.lossyScale.x; float body = 9f, head = 9f; Vector3 worstB = default, worstH = default; string whoB = "", whoH = "";
        var mesh = new Mesh();
        void Test(Vector3 w, bool isHead, System.Func<string> who)
        {
            var lp = L.InverseTransformPoint(w); if (lp.z < -0.61f || lp.z > (isHead ? 0.36f : -0.16f)) return;
            float c = (new Vector2(lp.x, lp.y).magnitude - R(lp.z)) * sc;
            if (isHead) { if (c < head) { head = c; worstH = lp; whoH = who(); } if (lp.y > 0.01f && c < HeadAbove) HeadAbove = c; } else if (c < body) { body = c; worstB = lp; whoB = who(); }
        }
        foreach (var r in man.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy || r.transform.IsChildOf(L) || r is ParticleSystemRenderer) continue;
            if (r.GetComponentInParent<WeaponController>() == null) continue;
            bool isHead = r.name.StartsWith("Head ");
            if (r is SkinnedMeshRenderer smr && smr.sharedMesh)
            {
                smr.BakeMesh(mesh, true); var m = smr.transform.localToWorldMatrix;
                var vs = mesh.vertices; var bw = smr.sharedMesh.boneWeights; var bn = smr.bones;
                for (int i = 0; i < vs.Length; i++) { int ii = i; if (!isHead && HandBone(bw, bn, i, vs.Length)) continue; Test(m.MultiplyPoint3x4(vs[i]), isHead, () => r.name + (bw.Length == vs.Length && bn.Length > bw[ii].boneIndex0 && bn[bw[ii].boneIndex0] ? "/" + bn[bw[ii].boneIndex0].name + $" {bw[ii].weight0:F2}" : "")); }
            }
            else if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh && mf.sharedMesh.isReadable && !GunFactory.Find(r.transform.root, "Muzzle"))
                foreach (var v in mf.sharedMesh.vertices) Test(r.transform.TransformPoint(v), isHead, () => r.name);
        }
        Object.Destroy(mesh);
        var an = man.GetComponentInChildren<Animator>(); var wcm = man.GetComponent<WeaponController>();
        var ua = an ? an.GetBoneTransform(wcm && wcm.LauncherLeft ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm) : null;
        string where = "";
        if (ua)
        {
            var wp = L.TransformPoint(worstB) - ua.position; var mt = man.transform;
            where = $" [{Vector3.Dot(wp, mt.right) * 100f:+0;-0} right {Vector3.Dot(wp, mt.up) * 100f:+0;-0} up {Vector3.Dot(wp, mt.forward) * 100f:+0;-0} fwd cm from the upper arm's joint, " +
                    $"{(new Vector2(worstB.x, worstB.y)).magnitude * sc * 100f:F1} cm from the bore; the bore {Vector3.Dot(L.position - ua.position, Vector3.up) * 100f:F1} cm over the joint]";
        }
        RpgClearInfo = $"the tube {body * 100f:F1} cm clear of his body and kit (closest: {whoB} at {worstB.z:F2} m along it{where}), {head * 100f:F1} cm clear of his head (closest at {worstH.z:F2} m)";
        return (body, head);
    }

    IEnumerator Pictures()
    {
        board.SetActive(false);
        EnemyAI Pick()
        {
            EnemyAI best = null; float bd = float.MaxValue; var eye = pc.transform.position + Vector3.up * 1.6f;
            foreach (var e in EnemyAI.All) if (e && e.isActiveAndEnabled)
            {
                var to = e.transform.position + Vector3.up * 1.2f - eye; float d = to.magnitude;
                if (d < 12f || d > 70f || d > bd) continue;
                if (Physics.Raycast(eye, to.normalized, out var h, d - 0.5f) && !h.collider.transform.IsChildOf(pc.transform) && !h.collider.transform.IsChildOf(e.transform)) continue;
                best = e; bd = d;
            }
            return best;
        }
        EnemyAI man = null; float t0 = Time.time;
        while (!man && Time.time - t0 < 40f) { man = Pick(); if (!man) yield return new WaitForSeconds(0.5f); }
        bool brought = false;
        if (!man)
        {
            // none in sight: the nearest one is brought out 25 m in front of him, on the ground of the Corniche
            t0 = Time.time; while (Time.time - t0 < 30f && !EnemyAI.All.Exists(e => e && e.isActiveAndEnabled)) yield return new WaitForSeconds(0.5f);
            man = EnemyAI.All.Where(e => e && e.isActiveAndEnabled).OrderBy(e => Vector3.Distance(e.transform.position, pc.transform.position)).FirstOrDefault();
            if (!man) { L("[pictures] no man to aim at"); yield break; }
            brought = true;
        }
        man.enabled = false; var nav = man.GetComponent<UnityEngine.AI.NavMeshAgent>(); if (nav) { nav.isStopped = true; nav.enabled = false; }
        if (brought)
        {
            var spot = pc.transform.position + Quaternion.Euler(0, rig.yaw, 0) * Vector3.forward * 25f + Vector3.up * 20f;
            if (Physics.Raycast(spot, Vector3.down, out var gh, 60f)) spot = gh.point; else spot.y = pc.transform.position.y;
            var cc2 = man.GetComponent<CharacterController>(); if (cc2) cc2.enabled = false;
            man.transform.SetPositionAndRotation(spot, Quaternion.LookRotation(Vector3.ProjectOnPlane(pc.transform.position - spot, Vector3.up)));
            if (cc2) cc2.enabled = true;
        }
        foreach (var e in EnemyAI.All.ToList()) if (e && e != man) Destroy(e.gameObject);
        // (he stays on his feet for every gun: his health set out of reach - a private field of EnemyAI, set from here only)
        var hf = typeof(EnemyAI).GetField("health", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
        void Keep() { if (hf != null && man) hf.SetValue(man, hf.FieldType == typeof(int) ? (object)1000000 : 1e6f); }
        Keep();
        L($"[pictures] the man at {Vector3.Distance(pc.transform.position, man.transform.position):F0} m");
        IEnumerator Face(Vector3 at)
        {
            for (int i = 0; i < 40; i++)
            {
                var cr = cam.transform.position; var d = at - cr;
                rig.yaw = Quaternion.LookRotation(Vector3.ProjectOnPlane(d, Vector3.up)).eulerAngles.y; pc.yaw = rig.yaw;
                rig.pitch = -Mathf.Atan2(d.y, Vector3.ProjectOnPlane(d, Vector3.up).magnitude) * Mathf.Rad2Deg;
                yield return null;
            }
        }
        var list = new List<(string, System.Action, int)> { ("ak47", () => HeroRoster.Rifle = GunFactory.RifleAk47, 0), ("m249", () => HeroRoster.MachineGun = 1, 3), ("pkm", () => HeroRoster.MachineGun = 0, 3), ("svd", () => { }, 1), ("rpg", () => { }, 4) };
        foreach (var (nm, set, slot) in list)
        {
            set(); wc.ApplyLoadout(); wc.SelectSlot(slot); yield return new WaitForSeconds(1.4f);
            foreach (var side in new[] { "right", "left" })
            {
                wc.supportShoulder = side == "left"; yield return new WaitForSeconds(0.6f);
                var at = man.transform.position + Vector3.up * 1.25f;
                Keep();
                foreach (var st in new[] { "ads", "fire" })
                {
                    { float tw = Time.time; while ((wc.Reloading || pc.ArmsBusy || wc.W.mag <= 0 || pc.frozen) && Time.time - tw < 10f) yield return null; }
                    wc.aimHeld = pc.aiming = st == "ads"; yield return Face(at); yield return new WaitForSeconds(0.5f);
                    if (st == "fire" && nm != "rpg") { wc.fireHeld = true; yield return new WaitForSeconds(0.09f); }
                    else if (st == "fire") { wc.fireHeld = true; yield return null; yield return null; wc.fireHeld = false; yield return new WaitForSeconds(0.06f); }
                    var g = Held(); var m = g ? GunFactory.Find(g, "Muzzle") : null; var aim = AimPoint(out var ad);
                    L($"[pictures] {nm} {side} {st}: the man {Vector3.Distance(cam.transform.position, at):F0} m off, the crosshair on {(Ray(cam.ViewportPointToRay(new Vector3(0.5f, 0.5f)).origin, cam.ViewportPointToRay(new Vector3(0.5f, 0.5f)).direction, out var hh) ? hh.collider.name : "nothing")} at {ad:F1} m; muzzle {(g && m ? Vector3.Angle(g.forward, aim - m.position) : -1):F1} deg off it; support {PlayerBodyPose.SupportGap * 100f:F1} cm");
                    yield return Shot($"tpsaim_{tag}_pic_{nm}_{side}_{st}.png");
                    wc.fireHeld = false; wc.aimHeld = pc.aiming = false;
                }
            }
            wc.supportShoulder = false;
        }
        // up at a rooftop, down at a man close and low (the M249 and the AK, both shoulders)
        HeroRoster.Rifle = GunFactory.RifleAk47; wc.ApplyLoadout(); wc.SelectSlot(0); yield return new WaitForSeconds(1.2f);
        var me = pc.transform.position;
        // up at a sniper on a real rooftop (owner, Dec 2026: the open sky was no proof): the roof is found by dropping rays on
        // the buildings round him - flat, 6-25 m above his feet, 15-60 m off, in sight of the camera - and the man set on it
        {
            Vector3 roof = default, spot = default; float bestUp = 0f, bestH = 0f; var eye0 = cam.transform.position;
            for (int yd = 0; yd < 360; yd += 8)
                for (float d = 15f; d <= 60f; d += 3f)
                {
                    var dir = Quaternion.Euler(0, yd, 0) * Vector3.forward; var top = me + dir * d + Vector3.up * 60f;
                    if (!Physics.Raycast(top, Vector3.down, out var rh, 80f) || rh.normal.y < 0.9f) continue;
                    float hgt = rh.point.y - me.y; if (hgt < 6f || hgt > 25f) continue;
                    // (to the roof's edge on his side: from a point in the middle of a roof the front of the building hides the man -
                    //  the crosshair stopped on its balconies at 29 m. Walked toward him until the roof drops away, 0.8 m back from there)
                    var toMe = Vector3.ProjectOnPlane(me - rh.point, Vector3.up).normalized; var edge = rh.point; bool found = false;
                    for (float st = 0.4f; st < 12f; st += 0.4f)
                    {
                        var q = rh.point + toMe * st;
                        if (!Physics.Raycast(q + Vector3.up * 3f, Vector3.down, out var qh, 6f) || qh.point.y < rh.point.y - 1.5f) { edge = rh.point + toMe * Mathf.Max(0f, st - 0.5f); found = true; break; }
                    }
                    if (!found || !Physics.Raycast(edge + Vector3.up * 3f, Vector3.down, out var eh, 6f)) continue;
                    rh = eh;
                    // (he walks to where the roof's edge is 28 deg over his eye, on the open ground in front of the building: from
                    //  where he stood every roof in sight was either hidden by its own front or past the camera's 50 deg)
                    float hd = (rh.point.y + 1.25f - (me.y + 1.6f)) / Mathf.Tan(28f * Mathf.Deg2Rad);
                    var stand = rh.point + toMe * hd;
                    if (!Physics.Raycast(stand + Vector3.up * 40f, Vector3.down, out var gh, 80f) || Mathf.Abs(gh.point.y - me.y) > 1.5f || gh.normal.y < 0.85f) continue;
                    if (Physics.CheckCapsule(gh.point + Vector3.up * 0.5f, gh.point + Vector3.up * 1.7f, 0.4f, ~0, QueryTriggerInteraction.Ignore) &&
                        Physics.OverlapCapsule(gh.point + Vector3.up * 0.5f, gh.point + Vector3.up * 1.7f, 0.4f, ~0, QueryTriggerInteraction.Ignore).Any(c => !c.transform.IsChildOf(pc.transform) && !c.transform.IsChildOf(man.transform))) continue;
                    eye0 = gh.point + Vector3.up * 1.6f;
                    var head = rh.point + Vector3.up * 1.25f; var to = head - eye0;
                    if (Physics.Raycast(eye0, to.normalized, out var lh, to.magnitude - 0.6f) && !lh.collider.transform.IsChildOf(pc.transform) && lh.distance < to.magnitude - 1f) continue;      // (a parapet within 1 m of him is allowed: his head shows over it)
                    float up = Mathf.Atan2(to.y, Vector3.ProjectOnPlane(to, Vector3.up).magnitude) * Mathf.Rad2Deg;
                    if (up < 12f || up > 40f) continue;            // (the camera looks no more than 50 deg up; 52 left him over the crosshair)
                    if (bestUp == 0f || Mathf.Abs(up - 28f) + Mathf.Abs(hgt - 12f) * 0.3f < Mathf.Abs(bestUp - 28f) + Mathf.Abs(bestH - 12f) * 0.3f) { bestUp = up; bestH = hgt; roof = rh.point; spot = gh.point; }
                }
            if (bestUp == 0f) L("[pictures] no rooftop in sight of him");
            else
            {
                var pcc = pc.GetComponent<CharacterController>(); if (pcc) pcc.enabled = false;
                var back = pc.transform.position; pc.transform.position = spot; if (pcc) pcc.enabled = true;
                yield return new WaitForSeconds(0.8f);
                var cc3 = man.GetComponent<CharacterController>(); if (cc3) cc3.enabled = false;
                man.transform.SetPositionAndRotation(roof, Quaternion.LookRotation(Vector3.ProjectOnPlane(spot - roof, Vector3.up)));
                if (cc3) cc3.enabled = true;          // (his collider back: off, the crosshair's ray went through him)
                Physics.SyncTransforms();
                L($"[pictures] the sniper on a roof {roof.y - spot.y:F1} m above him, {Vector3.ProjectOnPlane(roof - spot, Vector3.up).magnitude:F0} m off, {bestUp:F0} deg up (he walked {Vector3.Distance(back, spot):F0} m to see him)");
                foreach (var side in new[] { "right", "left" })
                    foreach (var st in new[] { "ads", "fire" })
                    {
                        Keep(); wc.supportShoulder = side == "left"; var at = man.transform.position + Vector3.up * 1.25f;
                        wc.aimHeld = pc.aiming = true; yield return Face(at); yield return new WaitForSeconds(0.6f);
                        if (st == "fire") { wc.fireHeld = true; yield return new WaitForSeconds(0.09f); }
                        var g = Held(); var m = g ? GunFactory.Find(g, "Muzzle") : null; var aim = AimPoint(out var ad);
                        var cr = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f)); bool onHim = Physics.Raycast(cr.origin, cr.direction, out var ch, 200f) && ch.collider.transform.IsChildOf(man.transform);
                        L($"[pictures] ak47 {side} roof {st} (pitch {rig.pitch:+0;-0}): the crosshair {(onHim ? "on the sniper" : "OFF the sniper")} at {ad:F1} m; muzzle {(g && m ? Vector3.Angle(g.forward, aim - m.position) : -1):F1} deg off it; support {PlayerBodyPose.SupportGap * 100f:F1} cm");
                        yield return Shot($"tpsaim_{tag}_pic_ak47_{side}_roof_{st}.png"); wc.fireHeld = false; wc.aimHeld = pc.aiming = false;
                    }
                if (pcc) pcc.enabled = false; pc.transform.position = back; if (pcc) pcc.enabled = true; yield return new WaitForSeconds(0.5f);
            }
        }
        foreach (var (nm, pitch) in new[] { ("down", 40f) })
            foreach (var side in new[] { "right", "left" })
            {
                wc.supportShoulder = side == "left"; rig.pitch = pitch; wc.aimHeld = pc.aiming = true; yield return new WaitForSeconds(1.0f);
                wc.fireHeld = true; yield return new WaitForSeconds(0.09f);
                var g = Held(); var m = g ? GunFactory.Find(g, "Muzzle") : null; var aim = AimPoint(out var ad);
                L($"[pictures] ak47 {side} {nm} (pitch {pitch:+0;-0}): aim at {ad:F1} m; muzzle {(g && m ? Vector3.Angle(g.forward, aim - m.position) : -1):F1} deg off it; support {PlayerBodyPose.SupportGap * 100f:F1} cm; butt {PlayerBodyPose.LastButtGap * 100f:F1} cm");
                yield return Shot($"tpsaim_{tag}_pic_ak47_{side}_{nm}.png"); wc.fireHeld = false; wc.aimHeld = pc.aiming = false;
            }
        wc.supportShoulder = false; rig.pitch = 0f;
    }
    static float Med(IEnumerable<float> v) { var a = v.OrderBy(x => x).ToArray(); return a.Length == 0 ? -1 : a[a.Length / 2]; }
    void Finish() { log?.Close(); Application.Quit(); }
}
