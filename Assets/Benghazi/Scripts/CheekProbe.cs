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
        var guns = new (string name, int rifle, int mg, int slot)[] { ("ak47", GunFactory.RifleAk47, -1, 0), ("m4a1", GunFactory.RifleM4a1, -1, 0), ("hk_mg5", -1, 2, 3) };
        foreach (var g in guns)
        {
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
                foreach (bool aim in new[] { false, true })
                {
                    wc.aimHeld = aim; yield return new WaitForSeconds(1.4f); yield return new WaitForEndOfFrame();
                    var head = body.Bone(HumanBodyBones.Head); var sho = body.Bone(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                    var at = head ? head.position - Vector3.up * 0.06f : pc.transform.position + Vector3.up * 1.5f;
                    string st = aim ? "sights" : "ready";
                    Pic($"tp_{g.name}_{sh}_{st}_side.png", at, new Vector3(s * 0.95f, 0.05f, 0.15f), 34f);
                    if (sho) Pic($"tp_{g.name}_{sh}_{st}_front.png", (at + sho.position) * 0.5f, new Vector3(s * 0.55f, 0.12f, 0.85f), 34f);
                    L($"{g.name} {sh} {st}: {PlayerBodyPose.StanceInfo}; cheek cant {PlayerBodyPose.CantNow:F1} deg; trigger finger off {PlayerBodyPose.FingerOffNow:F2}");
                }
                wc.aimHeld = false;
            }
        }
        L("CheekProbe: done");
        log.Flush(); Application.Quit();
    }
}
