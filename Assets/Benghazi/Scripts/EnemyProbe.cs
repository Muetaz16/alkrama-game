using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

// Benghazi.exe -enemyprobe: the enemies' bodies, moves, hits and deaths in the game (owner, Dec 2026). Writes
// ../unity_shots_urp/enemyprobe.log and enemy_*.png:
//   A the lineup     one of each of the seven characters, held still and aiming at you (both hands on the rifle by
//                    their IK, as in a fight): the row, each one close, crouched, walking; the left palm's distance
//                    from the handguard
//   B hits, deaths   a round in the chest (the flinch), one past the head, the wounded man limping (his planted foot's
//                    slide), killed by a round in the open, killed against a concrete block behind him, killed by a
//                    blast 3 m off - each filmed; the ragdoll's top speed, its knees' and elbows' bend (never the
//                    wrong way), how far the body went, where it came to rest, when it froze
//   C many dead      twelve men killed at once: the frame time before and after, the bodies moving at once (at most
//                    five), all frozen a few seconds later
[DefaultExecutionOrder(32000)]
public class EnemyProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-enemyprobe")) return;
        on = true; var go = new GameObject("EnemyProbe"); DontDestroyOnLoad(go); go.AddComponent<EnemyProbe>();
    }

    StreamWriter log; string dir; Camera cam; PlayerController pc; GameObject prefab;
    void L(string s) { log.WriteLine($"{Time.realtimeSinceStartup:F1}  {s}"); log.Flush(); }
    static string P(bool ok) => ok ? "PASS" : "FAIL";

    // the camera held where the shot wants it on every frame, last of all and again just before it draws (in first
    // person the game takes it back each frame); his own rifle in view hidden while it is held
    bool holding; Vector3 hFrom, hAt; float hFov; WeaponController wcon; System.Func<(Vector3, Vector3)> follow;
    void Hold(Vector3 from, Vector3 at, float fov) { ThirdPersonCamera.Hold = true; holding = true; hFrom = from; hAt = at; hFov = fov; follow = null; Apply(); }
    void Follow(System.Func<(Vector3, Vector3)> f, float fov) { ThirdPersonCamera.Hold = true; holding = true; follow = f; hFov = fov; Apply(); }
    void Apply()
    {
        if (!holding || !cam) return;
        if (follow != null) { try { (hFrom, hAt) = follow(); } catch (System.Exception) { follow = null; } }      // (what it followed is gone)
        cam.transform.position = hFrom; cam.transform.LookAt(hAt); cam.fieldOfView = hFov;
        if (wcon && wcon.View) wcon.View.visible = false;
    }
    void LateUpdate() => Apply();
    void OnEnable() => UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += BeforeDraw;
    void OnDisable() => UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= BeforeDraw;
    void BeforeDraw(UnityEngine.Rendering.ScriptableRenderContext c, Camera k) { if (k == cam) Apply(); }
    IEnumerator Snap(string file)
    {
        yield return new WaitForEndOfFrame();
        var tex = ScreenCapture.CaptureScreenshotAsTexture(); File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG()); Destroy(tex);
    }
    IEnumerator Frame(Vector3 from, Vector3 at, string file, float fov = 45f)
    {
        for (int i = 0; i < 3; i++) { Hold(from, at, fov); yield return new WaitForEndOfFrame(); }
        yield return Snap(file);
    }

    static Vector3 Ground(Vector3 p)
    {
        if (Physics.Raycast(p + Vector3.up * 4f, Vector3.down, out var h, 10f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return h.point;
        return p;
    }

    // one man, his character chosen (it is put on him in his Start, so a frame each - else the last choice wins)
    EnemyAI last;
    IEnumerator Man(int look, Vector3 at, Quaternion rot)
    {
        EnemyLook.ForceNext(look);
        last = Instantiate(prefab, Ground(at), rot).GetComponent<EnemyAI>();
        yield return null;
        var ag = last ? last.GetComponent<UnityEngine.AI.NavMeshAgent>() : null; if (ag) ag.enabled = false;    // held by the probe: the agent would turn him back
    }

    IEnumerator Start()
    {
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "enemy_*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "enemyprobe.log"));
        yield return new WaitForSecondsRealtime(1.2f);
        Loc.Set(Loc.Lang.Arabic);
        HeroRoster.Mode = HeroRoster.MissionMode.FreeAssault; Difficulty.Set(Difficulty.Level.Advanced, "enemyprobe");
        GameStart.DeployForTest(HeroRoster.MissionMode.FreeAssault);
        yield return new WaitForSecondsRealtime(2.0f);
        cam = Camera.main; pc = FindFirstObjectByType<PlayerController>(); var wc = pc.GetComponent<WeaponController>(); wcon = wc; var ph = pc.GetComponent<PlayerHealth>();
        var rig = FindFirstObjectByType<ThirdPersonCamera>();
        pc.externalInput = true; if (wc) { wc.externalInput = true; if (wc.View) wc.View.visible = false; } if (rig) rig.externalInput = true; if (ph) ph.invulnerable = true;
        var sp = FindAnyObjectByType<EnemySpawner>(); prefab = sp ? sp.enemyPrefab : null;
        foreach (var s in FindObjectsByType<EnemySpawner>(FindObjectsSortMode.None)) s.enabled = false;
        foreach (var e in FindObjectsByType<EnemyAI>(FindObjectsSortMode.None)) e.gameObject.SetActive(false);
        foreach (var e in FindObjectsByType<SquadMateAI>(FindObjectsSortMode.None)) e.gameObject.SetActive(false);
        if (!prefab) { L("no enemy prefab - FAIL"); log.Close(); Application.Quit(); yield break; }
        L($"enemy characters: {EnemyLook.Count} ({string.Join(", ", Enumerable.Range(0, EnemyLook.Count).Select(EnemyLook.NameOf))}); {SystemInfo.graphicsDeviceName}, {Screen.width}x{Screen.height}");

        var fw = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized; var rt = Vector3.Cross(Vector3.up, fw);
        var origin = pc.transform.position;
        var eye = origin + Vector3.up * 1.55f;

        // ================================================================ A. the lineup
        int n = Mathf.Max(1, EnemyLook.Count); var men = new List<EnemyAI>();
        var centre = origin + fw * 6.5f;
        for (int i = 0; i < n; i++) { yield return Man(i, centre + rt * ((i - (n - 1) * 0.5f) * 1.7f), Quaternion.LookRotation(-fw)); men.Add(last); }
        yield return null;
        foreach (var e in men) { e.probeStill = true; e.probeAim = eye; }
        yield return new WaitForSeconds(1.5f);
        yield return Frame(centre - fw * 5.2f + Vector3.up * 1.45f, centre + Vector3.up * 1.0f, "enemy_A_lineup.png", 52f);
        var grip = new List<float>();
        for (int i = 0; i < men.Count; i++)
        {
            var e = men[i]; var a = e.GetComponentInChildren<Animator>();
            // the left wrist on the rifle's GripL (where the wrist sits holding the handguard), and the palm on the gun
            // itself: its nearest point of the rifle's meshes
            var hand = a.GetBoneTransform(HumanBodyBones.LeftHand); var mid = a.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            var palm = mid ? Vector3.Lerp(hand.position, mid.position, 0.6f) : hand.position;
            float d = e.ProbeGripL ? Vector3.Distance(hand.position, e.ProbeGripL.position) * 100f : -1f;
            float onGun = 99f;
            if (e.ProbeRifle) foreach (var mf in e.ProbeRifle.GetComponentsInChildren<MeshFilter>()) { if (!mf.sharedMesh || !mf.sharedMesh.isReadable) continue; var lm = mf.transform.worldToLocalMatrix; var lp = lm.MultiplyPoint3x4(palm); foreach (var vv in mf.sharedMesh.vertices) onGun = Mathf.Min(onGun, Vector3.Distance(mf.transform.TransformPoint(vv), palm) * 100f); }
            grip.Add(Mathf.Max(d, onGun < 98f ? onGun - 2f : 0f));
            var body = e.GetComponentsInChildren<SkinnedMeshRenderer>().FirstOrDefault(r => r.enabled);
            L($"A {i} {EnemyLook.NameOf(i)}: body {(body ? body.sharedMesh.name : "none")} ({(body ? body.sharedMesh.triangles.Length / 3 : 0)} triangles), material {(body ? body.sharedMaterial.name : "")} smoothness map {(body && body.sharedMaterial.GetTexture("_MetallicGlossMap") ? "yes" : "no")}; left wrist {d:F1} cm from GripL, the palm {(onGun < 98f ? onGun.ToString("F1") + " cm" : "(no readable mesh)")} from the rifle");
            var ef = e.transform.forward; var er = e.transform.right;
            yield return Frame(e.transform.position + ef * 1.7f + er * 0.55f + Vector3.up * 1.45f, e.transform.position + Vector3.up * 1.15f, $"enemy_A_close_{i}_{EnemyLook.NameOf(i)}.png", 38f);
        }
        L($"A the left hand on the handguard (the wrist on GripL, the palm on the rifle): worst {grip.Max():F1} cm - {P(grip.Max() < 4f)}");
        foreach (var e in men) e.probeCrouch = true;
        yield return new WaitForSeconds(1.2f);
        yield return Frame(centre - fw * 5.0f + rt * 1.5f + Vector3.up * 1.1f, centre + Vector3.up * 0.7f, "enemy_A_crouch.png", 50f);
        yield return Frame(centre + rt * 5.5f + Vector3.up * 1.0f, centre + Vector3.up * 0.7f, "enemy_A_crouch_side.png", 50f);
        // the launcher man: the tube across his back; then on his right shoulder for the shot, his left hand under it
        {
            foreach (var x in men) x.probeCrouch = false;
            var e = men[0]; EnemyThreats.ProbeRpg(e); yield return new WaitForSeconds(0.8f);
            var ef = e.transform.forward; var er = e.transform.right; var ep = e.transform.position; var a = e.GetComponentInChildren<Animator>();
            yield return Frame(ep - ef * 2.1f + er * 0.9f + Vector3.up * 1.5f, ep + Vector3.up * 1.2f, "enemy_R_tube_on_back.png", 40f);
            e.ShoulderRocket(5f); yield return new WaitForSeconds(0.9f);
            if (e.tube)
            {
                var sh = a.GetBoneTransform(HumanBodyBones.RightUpperArm); var lh = a.GetBoneTransform(HumanBodyBones.LeftHand);
                float onSh = Vector3.Distance(e.tube.position + e.tube.rotation * RpgModel.Shoulder, sh.position + Vector3.up * 0.075f) * 100f;
                float grip2 = Vector3.Distance(lh.position, e.tube.position + e.tube.rotation * RpgModel.GripL) * 100f;
                float off = Vector3.Angle(e.tube.forward, eye - e.tube.position);
                L($"R the launcher for the shot: its shoulder rest {onSh:F1} cm from his right shoulder, his left hand {grip2:F1} cm from its grip, the tube {off:F0} deg off the man it is fired at - {P(onSh < 3f && grip2 < 6f && off < 12f)}");
            }
            else L("R the launcher: no tube on him - FAIL");
            yield return Frame(ep + ef * 2.0f + er * 1.3f + Vector3.up * 1.5f, ep + Vector3.up * 1.3f, "enemy_R_shouldered_front.png", 38f);
            yield return Frame(ep + er * 2.3f + Vector3.up * 1.45f, ep + Vector3.up * 1.3f, "enemy_R_shouldered_side.png", 38f);
            e.RocketAway(); yield return new WaitForSeconds(0.5f);
        }
        foreach (var e in men) { e.probeCrouch = false; e.probeWalk = new Vector2(0, 1.4f); }
        yield return new WaitForSeconds(1.0f);
        Hold(centre + rt * 6.5f + Vector3.up * 1.2f, centre + Vector3.up * 0.95f, 48f);
        for (int k = 0; k < 6; k++) { yield return Snap($"enemy_A_walk_{k}.png"); yield return new WaitForSeconds(0.11f); }
        foreach (var e in men) if (e) Destroy(e.gameObject);
        yield return null;

        // ================================================================ B. hits and deaths
        var spot = origin + fw * 6f + rt * 1.5f;
        var side = spot + rt * 4.2f + Vector3.up * 1.2f;
        // B1 a round in the chest: the flinch
        yield return Man(1, spot, Quaternion.LookRotation(-fw)); var m1 = last; yield return null; m1.probeStill = true; m1.probeAim = eye;
        yield return new WaitForSeconds(1.0f);
        Hold(spot - fw * 3.2f + rt * 1.6f + Vector3.up * 1.4f, spot + Vector3.up * 1.15f, 42f);
        yield return Snap("enemy_B1_flinch_0.png");
        int f0 = EnemyAI.Flinches; m1.Hit(8f, m1.transform.position + Vector3.up * 1.3f, fw);
        float peak = 0;
        for (int k = 1; k <= 4; k++) { float t0 = Time.time; while (Time.time - t0 < 0.1f) { peak = Mathf.Max(peak, m1.FlinchWeight); yield return null; } yield return Snap($"enemy_B1_flinch_{k}.png"); }
        L($"B1 a round in the chest: flinches {EnemyAI.Flinches - f0}, the flinch's weight up to {peak:F2}, alive {!m1.IsDead} - {P(EnemyAI.Flinches > f0 && !m1.IsDead)}");
        // B2 one past the head (a light graze)
        m1.Hit(2f, m1.transform.position + Vector3.up * 1.7f, fw);
        yield return new WaitForSeconds(0.2f); yield return Snap("enemy_B2_head_flinch.png");
        yield return new WaitForSeconds(0.8f);
        // B3 wounded: the limp
        m1.health = 0.25f * Difficulty.P.enemyHealth; m1.probeAim = m1.transform.position + rt * 30f + Vector3.up * 1.4f;   // down his own path (he turns to what he aims at)
        m1.transform.rotation = Quaternion.LookRotation(rt);
        m1.probeWalk = new Vector2(0, EnemyAI.InjuredS); m1.probeMove = false;
        var an = m1.GetComponentInChildren<Animator>(); var fL = an.GetBoneTransform(HumanBodyBones.LeftFoot); var fR = an.GetBoneTransform(HumanBodyBones.RightFoot);
        // first held where he stands, the limp playing: the clip's own pace is how fast his planted foot goes back
        // under him (along his forward, signed: back is +), at the speed the game plays it
        yield return new WaitForSeconds(1.0f);
        {
            var sumF = new float[2]; var ttF = new float[2]; float sum = 0, tt = 0; var lo2 = new[] { 9f, 9f }; var last2 = new[] { fL.position, fR.position }; var dn = new[] { false, false }; var ff = new[] { fL, fR };
            for (float t = 0; t < 3f; t += Time.deltaTime)
            {
                yield return null;
                for (int f = 0; f < 2; f++)
                {
                    float h = ff[f].position.y - m1.transform.position.y; lo2[f] = Mathf.Min(lo2[f], h); bool down = h < lo2[f] + 0.025f;
                    if (down && dn[f] && t > 0.3f) { float bk = -Vector3.Dot(ff[f].position - last2[f], m1.transform.forward); sum += bk; tt += Time.deltaTime; sumF[f] += bk; ttF[f] += Time.deltaTime; }
                    dn[f] = down; last2[f] = ff[f].position;
                }
            }
            L($"B3 the limp's own pace (held in place, played x{an.GetFloat("HurtSpeed"):F2}): the planted foot goes back under him at {sum / Mathf.Max(tt, 1e-3f) * 100:F0} cm/s ({tt:F1} s planted): the left {sumF[0] / Mathf.Max(ttF[0], 1e-3f) * 100:F0} cm/s over {ttF[0]:F1} s, the right {sumF[1] / Mathf.Max(ttF[1], 1e-3f) * 100:F0} cm/s over {ttF[1]:F1} s");
        }
        m1.probeMove = true;
        yield return new WaitForSeconds(1.2f);
        // a foot is planted while it is within 2.5 cm of its lowest; its slide over the ground then is what is measured
        var stanceAt = new Vector3[2]; var stanceT = new float[2]; var slideF = new float[2]; var plantF = new float[2]; float slide = 0, plantedT = 0; var feet = new[] { fL, fR }; var lastF = new[] { fL.position, fR.position }; var low = new[] { 9f, 9f };
        var wasDown = new[] { false, false }; float gy0 = m1.transform.position.y;
        Follow(() => (m1.transform.position - fw * 3.8f + rt * 0.5f + Vector3.up * 1.0f, m1.transform.position + Vector3.up * 0.8f), 46f);   // from the side of his path
        for (int k = 0; k < 12; k++)
        {
            float t0 = Time.time;
            while (Time.time - t0 < 0.25f)
            {
                yield return null;
                for (int f = 0; f < 2; f++)
                {
                    float h = feet[f].position.y - gy0; low[f] = Mathf.Min(low[f], h);
                    bool down = h < low[f] + 0.025f;
                    // each stance measured whole: where the foot came down to where it lifted (frame-to-frame sums
                    // counted the animation's jitter against the body's own motion as slide)
                    if (down && !wasDown[f]) { stanceAt[f] = feet[f].position; stanceT[f] = 0f; }
                    if (down) stanceT[f] += Time.deltaTime;
                    if (!down && wasDown[f] && stanceT[f] > 0.1f) { float dd = Vector3.ProjectOnPlane(lastF[f] - stanceAt[f], Vector3.up).magnitude; slide += dd; plantedT += stanceT[f]; slideF[f] += dd; plantF[f] += stanceT[f]; }
                    wasDown[f] = down; lastF[f] = feet[f].position;
                }
            }
            yield return Snap($"enemy_B3_limp_{k}.png");
        }
        float sL = slideF[0] / Mathf.Max(plantF[0], 1e-3f), sR = slideF[1] / Mathf.Max(plantF[1], 1e-3f);
        float slideV = Mathf.Min(sL, sR);      // the foot he stands on; the hurt one drags on purpose (Injured_Walk)
        L($"B3 wounded below {EnemyAI.InjuredAt * 100:F0}%: limping {m1.Injured}, the limp's weight {m1.HurtWeight:F2}, walking {EnemyAI.InjuredS:F2} m/s; down on the ground the left foot moves {sL * 100:F0} cm/s ({plantF[0]:F1} s), the right {sR * 100:F0} cm/s ({plantF[1]:F1} s) - the foot he stands on {slideV * 100:F0} cm/s (the body's own pace {EnemyAI.InjuredS * 100:F0}; the other drags) - {P(m1.HurtWeight > 0.7f && slideV < EnemyAI.InjuredS * 0.3f)}");
        follow = null; Destroy(m1.gameObject); yield return null;

        // B4 killed by a round in the open
        yield return Death("B4", 3, spot, Quaternion.LookRotation(-fw), m => m.Hit(400f, m.transform.position + Vector3.up * 1.35f, fw), side, 3f, 2.6f);
        // B5 killed against a concrete block behind him (he falls back over it, onto it, not through it)
        var block = GameObject.CreatePrimitive(PrimitiveType.Cube); block.name = "probe block"; block.transform.position = Ground(spot + fw * 0.85f) + Vector3.up * 0.45f; block.transform.rotation = Quaternion.LookRotation(rt); block.transform.localScale = new Vector3(0.6f, 0.9f, 2.4f);
        { var lit = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Select(r => r.sharedMaterial).FirstOrDefault(mm => mm && mm.shader && mm.shader.name.Contains("Lit") && mm.name.ToLower().Contains("concrete"))
                  ?? FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Select(r => r.sharedMaterial).FirstOrDefault(mm => mm && mm.shader && mm.shader.name.Contains("Universal Render Pipeline/Lit"));
          if (lit) block.GetComponent<Renderer>().sharedMaterial = lit; }
        yield return Death("B5", 5, spot, Quaternion.LookRotation(-fw), m => m.Hit(400f, m.transform.position + Vector3.up * 1.35f, fw), side, 3f, 2.6f, block.GetComponent<Collider>());
        Destroy(block);
        // B6 killed by a blast 3 m in front of him
        var bc = spot - fw * 3f;
        yield return Death("B6", 2, spot, Quaternion.LookRotation(-fw), m => { CombatFx.Explosion(bc); m.HitByBlast(180f, bc); }, spot + rt * 6.5f + Vector3.up * 1.6f - fw * 1f, 7f, 7.0f);

        // ================================================================ C. many dead at once
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        var crowd = new List<EnemyAI>();
        for (int i = 0; i < 12; i++) { yield return Man(i, origin + fw * (9f + (i / 4) * 2.2f) + rt * ((i % 4 - 1.5f) * 2.2f), Quaternion.LookRotation(-fw)); crowd.Add(last); }
        yield return null;
        foreach (var e in crowd) { e.probeStill = true; e.probeAim = eye; }
        Hold(origin - fw * 1f + Vector3.up * 2.2f, origin + fw * 11f + Vector3.up * 0.6f, 55f);
        yield return new WaitForSeconds(1.0f);
        var before = new List<float>(); float t1 = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t1 < 2f) { before.Add(Time.unscaledDeltaTime * 1000f); yield return null; }
        int made0 = EnemyRagdoll.Made;
        foreach (var e in crowd) e.Hit(400f, e.transform.position + Vector3.up * 1.3f, (e.transform.position - origin).normalized);
        float capAt = -9f; var after = new List<float>(); var afterAt = new List<float>(); int maxOn = 0; t1 = Time.realtimeSinceStartup; bool shot = false;
        while (Time.realtimeSinceStartup - t1 < 5f)
        {
            after.Add(Time.unscaledDeltaTime * 1000f); afterAt.Add(Time.realtimeSinceStartup - t1); maxOn = Mathf.Max(maxOn, EnemyRagdoll.ActiveCount);
            if (!shot && Time.realtimeSinceStartup - t1 > 0.9f) { shot = true; capAt = Time.realtimeSinceStartup - t1; yield return Snap("enemy_C_many_falling.png"); }
            yield return null;
        }
        yield return Snap("enemy_C_many_down.png");
        // the probe's own picture-taking left out (reading the screen back costs ~100 ms): the frames up to 0.2 s after it
        for (int i = after.Count - 1; i >= 0; i--) if (afterAt[i] >= capAt && afterAt[i] <= capAt + 0.2f) { after.RemoveAt(i); afterAt.RemoveAt(i); }
        float avgB = before.Average(), avgA = after.Skip(3).Average(), worstA = after.Skip(3).Max();
        int stillOn = EnemyRagdoll.ActiveCount;
        L($"C twelve killed at once: ragdolls made {EnemyRagdoll.Made - made0}, moving at once at most {maxOn} (the cap {EnemyRagdoll.MaxActive}) - {P(maxOn <= EnemyRagdoll.MaxActive)}; still moving 5 s later {stillOn} - {P(stillOn == 0)}; frame {avgB:F2} ms before, {avgA:F2} ms (worst {worstA:F1}) while they fell - the cost {avgA - avgB:F2} ms {P(avgA - avgB < 0.5f)}; build {EnemyRagdoll.BuildMs:F2} ms at worst; clips cut short on meeting something {EnemyRagdoll.CutShort}; elbows or knees turned back from past their limit {EnemyRagdoll.Corrected} steps; thrown too fast (clamped) {EnemyRagdoll.Exploded}");
        L("C the worst frames after the twelve: " + string.Join(", ", Enumerable.Range(0, after.Count).OrderByDescending(i => after[i]).Take(4).Select(i => $"{after[i]:F1} ms at {afterAt[i]:F2} s")) + "; the worst before: " + before.Max().ToString("F1") + " ms");
        L($"all: ragdolls activated {EnemyRagdoll.Activated}, frozen {EnemyRagdoll.Frozen}, top speed of any {EnemyRagdoll.WorstSpeed:F1} m/s; death clips used last: {EnemyAI.LastDeathClip}");
        foreach (var e in crowd) if (e) Destroy(e.gameObject);
        ThirdPersonCamera.Hold = false;
        L("done"); log.Close(); Application.Quit();
    }

    // one man killed by `kill`, filmed from `camAt`; then where his body went and how it lies
    IEnumerator Death(string tag, int look, Vector3 at, Quaternion rot, System.Action<EnemyAI> kill, Vector3 camAt, float maxTravel, float camBack, Collider block = null)
    {
        yield return Man(look, at, rot); var m = last; yield return null;
        m.probeStill = true; m.probeAim = cam.transform.position;
        yield return new WaitForSeconds(0.8f);
        var hips0 = m.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Hips).position;
        var rel = camAt - at;
        Hold(camAt, at + Vector3.up * 0.7f, 50f);
        yield return Snap($"enemy_{tag}_0.png");
        kill(m);
        string clip = EnemyAI.LastDeathClip;
        var rag = m.GetComponent<EnemyRagdoll>();
        float[] when = { 0.15f, 0.35f, 0.6f, 1.0f, 1.6f, 3.0f }; int k = 0; float t0 = Time.time;
        float minFlex = 999f, frozeAt = -1f, onAt = -1f; var fmin = new float[11]; var fmax = new float[11]; for (int i = 0; i < 11; i++) { fmin[i] = 999; fmax[i] = -999; } int nF = 0, badF = 0;
        if (rag) Follow(() => (rag.HipsPos + rel.normalized * Mathf.Max(3.2f, rel.magnitude * 0.8f) + Vector3.up * 0.4f, rag.HipsPos + Vector3.up * 0.2f), 50f);
        while (Time.time - t0 < 4.2f)
        {
            if (rag && rag.On && onAt < 0) onAt = Time.time - t0;
            if (rag && rag.On && !rag.IsFrozen) { nF++; bool bad = false; foreach (int h in EnemyRagdoll.Hinges) { float fx = rag.Flexion(h); minFlex = Mathf.Min(minFlex, fx); fmin[h] = Mathf.Min(fmin[h], fx); fmax[h] = Mathf.Max(fmax[h], fx); bad |= fx < -8f || fx > 155f; } if (bad) badF++; }
            if (rag && rag.IsFrozen && frozeAt < 0) frozeAt = Time.time - t0;
            if (k < when.Length && Time.time - t0 >= when[k]) { yield return Snap($"enemy_{tag}_{k + 1}.png"); k++; }
            yield return null;
        }
        if (!rag) { L($"{tag}: no ragdoll on him - FAIL"); Destroy(m.gameObject); yield break; }
        var hp = rag.HipsPos; float travel = Vector3.ProjectOnPlane(hp - hips0, Vector3.up).magnitude;
        float gy = Ground(hp).y, lift = hp.y - gy;
        string inside = "";
        if (block)
        {
            // inside its shape (not its world box: the block stands turned): a point deeper than 6 cm in
            var an = m.GetComponentInChildren<Animator>();
            foreach (HumanBodyBones b in new[] { HumanBodyBones.Hips, HumanBodyBones.Chest, HumanBodyBones.Head, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.LeftHand, HumanBodyBones.RightHand })
            {
                var t = an.GetBoneTransform(b); if (!t) continue; var cp = block.ClosestPoint(t.position);
                if ((cp - t.position).sqrMagnitude < 1e-8f)
                { var bc = (BoxCollider)block; var lp = block.transform.InverseTransformPoint(t.position); var ext = bc.size * 0.5f; var sc = block.transform.lossyScale;
                  float depth = Mathf.Min((ext.x - Mathf.Abs(lp.x)) * sc.x, (ext.y - Mathf.Abs(lp.y)) * sc.y, (ext.z - Mathf.Abs(lp.z)) * sc.z); if (depth > 0.06f) inside += b + " "; }
            }
        }
        float neck = rag.NeckTurn();
        L($"{tag}: bend from the bind pose, least .. most: " + string.Join(", ", EnemyRagdoll.Hinges.Select(h => $"{EnemyRagdoll.PartName(h)} {fmin[h]:F0}..{fmax[h]:F0}")));
        if (rag) L($"{tag}: past the limit in {badF} of {nF} frames while he fell; at rest: " + string.Join(", ", EnemyRagdoll.Hinges.Select(h => $"{EnemyRagdoll.PartName(h)} {rag.Flexion(h):F0}")) + $" - {P(EnemyRagdoll.Hinges.All(h => rag.Flexion(h) > -8f && rag.Flexion(h) < 155f))}");
        L($"{tag}: died by {clip}; the clip for {onAt:F2} s, then the ragdoll took him, top speed {rag.TopSpeed:F1} m/s - {P(rag.TopSpeed < 12f)}; knees and elbows bent at least {minFlex:F0} deg (the wrong way would be below -5) and at most {EnemyRagdoll.Hinges.Max(h => fmax[h]):F0} (the limit 140, knee 135) - {P(minFlex > -8f && EnemyRagdoll.Hinges.Max(h => fmax[h]) < 155f)}; chest to head {neck:F0} deg - {P(neck < 75f)}; the body went {travel:F2} m (at most {maxTravel} m) - {P(travel < maxTravel)}; hips {lift * 100:F0} cm above the ground under them - {P(lift > 0.02f && lift < (block ? 1.0f : 0.45f))}{(block ? " (by the block he may sit slumped against it or hang over it - so long as nothing of him is in it)" : "")}; still {frozeAt:F1} s after the round - {P(frozeAt > 0 && frozeAt <= 3.6f)}{(block ? $"; inside the block: {(inside == "" ? "nothing" : inside)} - {P(inside == "")}" : "")}");
        yield return Frame(hp + rel.normalized * 2.4f + Vector3.up * 1.3f, hp, $"enemy_{tag}_rest.png", 45f);
        follow = null; Destroy(m.gameObject); yield return null;
    }
}
