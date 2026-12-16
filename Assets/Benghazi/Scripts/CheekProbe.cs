using System.Collections;
using System.IO;
using UnityEngine;

// -cheekprobe (owner, 14 Dec 2026): the man in third person with the AK-47, the M4A1 and the HK MG5, from each shoulder,
// at the ready and on the sights - the butt in the pocket of the shoulder, the cheek down on the stock, the firing hand high
// on the grip with its index finger straight along the frame. Pictures from his firing side and from in front of that
// shoulder, close; the stance figures from PlayerBodyPose with each. Writes unity_shots_urp/cheek/cheek.log.
[DefaultExecutionOrder(32000)]
public class CheekProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-cheekprobe")) return;
        on = true; var go = new GameObject("CheekProbe"); DontDestroyOnLoad(go); go.AddComponent<CheekProbe>();
    }
    StreamWriter log; string dir; Camera cam; PlayerController pc; CharacterController pcc; WeaponController wc; ThirdPersonCamera rig; PlayerBodyPose body;
    void L(string s) { log.WriteLine($"{Time.realtimeSinceStartup:F1}  {s}"); log.Flush(); }
    void Update() { for (int i = EnemyAI.All.Count - 1; i >= 0; i--) { var x = EnemyAI.All[i]; if (x && x.gameObject.activeSelf) x.gameObject.SetActive(false); } }
    // a picture from a camera of its own, placed by the man's bones: from = the point looked at + offsets along his right, up, forward
    void Pic(string file, Vector3 at, Vector3 off, float fov)
    {
        var t = pc.transform; var go = new GameObject("cheek camera"); var c = go.AddComponent<Camera>(); c.CopyFrom(cam); c.fieldOfView = fov; c.nearClipPlane = 0.02f; c.enabled = false;
        go.transform.position = at + t.right * off.x + Vector3.up * off.y + t.forward * off.z; go.transform.rotation = Quaternion.LookRotation(at - go.transform.position, Vector3.up);
        var rt = new RenderTexture(960, 720, 24); c.targetTexture = rt; c.Render();
        RenderTexture.active = rt; var tex = new Texture2D(960, 720, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 960, 720), 0, 0); tex.Apply(); RenderTexture.active = null;
        File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG()); c.targetTexture = null; Destroy(rt); Destroy(tex); Destroy(go);
    }
    IEnumerator Start()
    {
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp/cheek")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "cheek.log"));
        yield return new WaitForSecondsRealtime(1.2f);
        Loc.Set(Loc.Lang.Arabic);
        HeroRoster.Mode = HeroRoster.MissionMode.FreeAssault; Difficulty.Set(Difficulty.Level.Advanced, "cheekprobe");
        GameStart.DeployForTest(HeroRoster.MissionMode.FreeAssault);
        yield return new WaitForSecondsRealtime(2.0f);
        cam = Camera.main; pc = FindFirstObjectByType<PlayerController>(); pcc = pc.GetComponent<CharacterController>(); wc = pc.GetComponent<WeaponController>();
        rig = FindFirstObjectByType<ThirdPersonCamera>(); body = pc.GetComponent<PlayerBodyPose>(); var ph = pc.GetComponent<PlayerHealth>();
        pc.externalInput = true; wc.externalInput = true; rig.externalInput = true; if (ph) ph.invulnerable = true;
        foreach (var s in FindObjectsByType<EnemySpawner>(FindObjectsSortMode.None)) s.enabled = false;
        foreach (var m in FindObjectsByType<SquadMateAI>(FindObjectsSortMode.None)) m.gameObject.SetActive(false);
        foreach (var b in FindObjectsByType<BattleSupport>(FindObjectsSortMode.None)) b.enabled = false;
        MissionDirector.Infiltrating = false; EnemyAI.Stealth = false;
        wc.SetView(false); yield return new WaitForSeconds(0.8f);
        var ca = System.Environment.GetCommandLineArgs(); string only = null;
        for (int i = 0; i + 1 < ca.Length; i++) { if (ca[i] == "-pose") PlayerBodyPose.PoseTune(ca[i + 1]); if (ca[i] == "-cheekgun") only = ca[i + 1]; }
        PlayerBodyPose.InfoWanted = true;
        var guns = new (string name, int rifle, int mg, int slot)[] { ("ak47", GunFactory.RifleAk47, -1, 0), ("m4a1", GunFactory.RifleM4a1, -1, 0), ("hk_mg5", -1, 2, 3) };
        foreach (var g in guns)
        {
            if (only != null && only != g.name) continue;
            HeroRoster.SecondWeapon = 0; HeroRoster.PrimaryWeapon = 0;
            if (g.rifle >= 0) { HeroRoster.Rifle = g.rifle; HeroRoster.RifleOptic = 0; HeroRoster.RifleStock = 0; }
            if (g.mg >= 0) { HeroRoster.MachineGun = g.mg; HeroRoster.PkmOptic = 0; }
            wc.ApplyLoadout(); yield return null;
            wc.SelectSlot(g.slot == 0 ? 2 : 0); yield return new WaitForSeconds(0.5f);
            wc.SelectSlot(g.slot); yield return new WaitForSeconds(1.6f);
            foreach (bool left in new[] { false, true })
            {
                wc.supportShoulder = left; wc.aimHeld = false; yield return new WaitForSeconds(1.8f);
                string sh = left ? "L" : "R"; float s = left ? -1 : 1;
                foreach (int stage in new[] { 0, 1, 2 })
                {
                    bool aim = stage > 0; wc.aimHeld = aim; wc.fireHeld = stage == 2; yield return new WaitForSeconds(stage == 2 ? 0.35f : 1.4f); yield return new WaitForEndOfFrame();
                    var head = body.Bone(HumanBodyBones.Head); var sho = body.Bone(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                    var at = head ? head.position - Vector3.up * 0.06f : pc.transform.position + Vector3.up * 1.5f;
                    // the trembling of his fingers: how far each joint turns in its own frame from one frame to the next, over 0.8 s
                    {
                        var an = new[] { HandAnatomy.Of(body.BodyAnimator, false), HandAnatomy.Of(body.BodyAnimator, true) }; var was = new Quaternion[2, 5, 3]; var sum = new float[2]; var top = new float[2]; var who = new string[2]; int fr = 0, jumps = 0; float t0 = Time.time;
                        while (Time.time - t0 < 0.8f)
                        {
                            yield return new WaitForEndOfFrame();
                            for (int h = 0; h < 2; h++) for (int i = 0; i < 5; i++) for (int j = 0; j < 3; j++)
                            {
                                if (an[h] == null) continue; var q = an[h].f[i][j].localRotation;
                                if (fr > 0) { float d = Quaternion.Angle(was[h, i, j], q); sum[h] += d / 15f; if (d > 5f) jumps++; if (d > top[h]) { top[h] = d; who[h] = $"{i}.{j}"; } }
                                was[h, i, j] = q;
                            }
                            fr++;
                        }
                        L($"   tremor {g.name} {(left ? "L" : "R")} stage {stage}: {fr} frames; right hand mean {sum[0] / Mathf.Max(1, fr - 1):F2} most {top[0]:F1} deg ({who[0]}); left hand mean {sum[1] / Mathf.Max(1, fr - 1):F2} most {top[1]:F1} ({who[1]}); joints over 5 deg in a frame {jumps}");
                    }
                    string st = stage == 2 ? "firing" : aim ? "sights" : "ready";
                    Pic($"tp_{g.name}_{sh}_{st}_side.png", at, new Vector3(s * 0.95f, 0.05f, 0.15f), 34f);
                    if (sho) Pic($"tp_{g.name}_{sh}_{st}_front.png", (at + sho.position) * 0.5f, new Vector3(s * 0.55f, 0.12f, 0.85f), 34f);
                    var hf = body.Bone(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal); var hs = body.Bone(left ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);
                    if (hf) { Pic($"fist_{g.name}_{sh}_{st}_far.png", hf.position, new Vector3(-s * 0.36f, 0.06f, -0.05f), 34f); Pic($"fist_{g.name}_{sh}_{st}_near.png", hf.position, new Vector3(s * 0.40f, 0.02f, 0.05f), 34f); Pic($"fist_{g.name}_{sh}_{st}_back.png", hf.position, new Vector3(-s * 0.20f, 0.10f, -0.34f), 34f); }
                    if (hs) { Pic($"sup_{g.name}_{sh}_{st}_near.png", hs.position, new Vector3(-s * 0.42f, 0.02f, 0.10f), 36f); Pic($"sup_{g.name}_{sh}_{st}_far.png", hs.position, new Vector3(s * 0.42f, 0.08f, 0.10f), 36f); }
                    var mid = pc.transform.position + Vector3.up * 0.95f;
                    Pic($"body_{g.name}_{sh}_{st}_side.png", mid, new Vector3(s * 3.0f, 0.15f, 0.3f), 42f); Pic($"body_{g.name}_{sh}_{st}_front.png", mid, new Vector3(-s * 1.3f, 0.15f, 2.7f), 42f);
                    L($"   fist: {body.FistCheck()}"); L($"   support: {PlayerBodyPose.SupportInfo}");
                    L($"{g.name} {sh} {st}: {PlayerBodyPose.StanceInfo}; cheek cant {PlayerBodyPose.CantNow:F1} deg; trigger finger off {PlayerBodyPose.FingerOffNow:F2}");
                }
                wc.aimHeld = false; wc.fireHeld = false;
            }
        }
        L("CheekProbe: done");
        log.Flush(); Application.Quit();
    }
}
