using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

// Benghazi.exe -beltprobe [-beltkinds 0,1]
// (15 Dec 2026) The machine guns' belts of whole rounds (MgBelt) and the PKM's new top cover (GunPkmCover): pictures and numbers.
//   - the PKM in the armoury's studio; in the hands, ready; the cover close up from three sides (a camera on the gun itself)
//   - the belt's swing: walking, strafing, the gun across to the other shoulder, a burst (the furthest it swung, in mm; the
//     links drawn in per round)
//   - the belt running out (5 rounds left), and the reload frame by frame: the old belt with the old box, the new one out of
//     the new box's mouth, the hand lifting it onto the tray, holding it there, the cover shut, the handle
// Writes to D:\Alkarama\beltwork\probe (pictures and belt_probe.log).
public class BeltProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-beltprobe")) return;
        on = true; var go = new GameObject("BeltProbe"); DontDestroyOnLoad(go); go.AddComponent<BeltProbe>();
    }

    StreamWriter log; string dir; int errors;
    void L(string s) { log.WriteLine(s); log.Flush(); }
    void OnLog(string msg, string st, LogType t) { if (t == LogType.Exception || t == LogType.Error) { errors++; if (errors < 15) L("ERR " + msg.Split('\n')[0]); } }

    IEnumerator Snap(string file) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(dir, file)); yield return null; }

    // a picture from a camera standing on the gun (its own space): eye at "from", looking at "at", field of view fov
    void Macro(Transform gun, Camera like, Vector3 from, Vector3 at, float fov, string file)
    {
        var go = new GameObject("macro cam"); var c = go.AddComponent<Camera>();
        go.transform.position = gun.TransformPoint(from); go.transform.rotation = Quaternion.LookRotation(gun.TransformPoint(at) - go.transform.position, gun.up);
        c.cullingMask = ~0; c.fieldOfView = fov; c.nearClipPlane = 0.005f; c.farClipPlane = 200f; c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = new Color(0.55f, 0.57f, 0.6f);
        var rt = new RenderTexture(1600, 1000, 24); c.targetTexture = rt; c.Render();
        RenderTexture.active = rt; var tx = new Texture2D(1600, 1000, TextureFormat.RGB24, false); tx.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0); tx.Apply();
        File.WriteAllBytes(Path.Combine(dir, file), tx.EncodeToPNG());
        RenderTexture.active = null; c.targetTexture = null; Destroy(rt); Destroy(tx); Destroy(go);
    }

    IEnumerator Start()
    {
        Application.runInBackground = true;
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../beltwork/probe")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir)) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "belt_probe.log")); Application.logMessageReceivedThreaded += OnLog;
        var kinds = new[] { 0, 1 };
        var cl = System.Environment.GetCommandLineArgs(); int ki = System.Array.IndexOf(cl, "-beltkinds");
        if (ki >= 0 && ki + 1 < cl.Length) kinds = cl[ki + 1].Split(',').Select(int.Parse).ToArray();
        yield return new WaitForSecondsRealtime(1.5f);

        HeroRoster.MgCamo = 0; HeroRoster.MgCamoFull = false;
        { int idx = WeaponPreview.Index(3, 0, 0); WeaponPreview.Picture(idx); yield return null; WeaponPreview.Save(idx, Path.Combine(dir, "armory_pkm.png")); }

        GameStart.DeployForTest(HeroRoster.MissionMode.VerticalSlice, 6);
        yield return new WaitForSeconds(3.0f);
        var pc = FindFirstObjectByType<PlayerController>(); if (!pc) { L("FAIL no player"); Finish(); yield break; }
        var ph = pc.GetComponent<PlayerHealth>(); if (ph) ph.invulnerable = true;
        foreach (var e in EnemyAI.All.ToList()) { if (!e) continue; e.enabled = false; foreach (var r in e.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = true; }
        var wc = pc.GetComponent<WeaponController>(); var rig = FindFirstObjectByType<ThirdPersonCamera>();
        pc.externalInput = true; wc.externalInput = true; rig.externalInput = true; HeroRoster.Unrestricted = true;
        float yaw0 = rig.yaw;

        foreach (int mk in kinds)
        {
            string key = GunFactory.MgKeys[mk];
            HeroRoster.MachineGun = mk; HeroRoster.PkmOptic = 0; wc.ApplyLoadout(); wc.SetView(true); wc.supportShoulder = false; wc.aimHeld = false; wc.SelectSlot(3);
            rig.yaw = yaw0; rig.pitch = 2f;
            yield return new WaitForSeconds(1.4f);
            var belt = FindObjectsByType<MgBelt>(FindObjectsSortMode.None).FirstOrDefault(b => b.enabled && b.isActiveAndEnabled);
            if (!belt) { L($"{key}: FAIL no driven belt"); continue; }
            var gun = belt.transform.parent; var vc = wc.View.ViewCamera;
            int units = belt.GetComponentsInChildren<Transform>(true).Count(t => t.name.StartsWith("belt round "));
            L($"\n=== {key}: belt of {units} rounds' places, pitch {belt.Pitch * 1000f:F1} mm, rounds {wc.weapons[3].mag}");
            yield return Snap($"{key}_fp_ready.png");
            if (mk == 0)
            {
                Macro(gun, vc, new Vector3(0.10f, 0.20f, -0.26f), new Vector3(0f, 0.09f, 0.02f), 30f, "pkm_cover_rear_right.png");
                Macro(gun, vc, new Vector3(-0.14f, 0.16f, -0.22f), new Vector3(0f, 0.09f, 0.02f), 30f, "pkm_cover_rear_left.png");
                Macro(gun, vc, new Vector3(0.30f, 0.11f, 0.03f), new Vector3(0f, 0.085f, 0.03f), 34f, "pkm_cover_right.png");
                Macro(gun, vc, new Vector3(0.05f, 0.13f, -0.30f), new Vector3(0f, 0.112f, 0.10f), 16f, "pkm_sight_eye.png");
            }
            Macro(gun, vc, new Vector3(0.26f * (GunFactory.GpmgInfo(mk).feedSide), 0.10f, 0.20f), new Vector3(0.03f * GunFactory.GpmgInfo(mk).feedSide, 0.03f, 0.13f), 32f, $"{key}_belt_rest.png");

            // the swing: standing still, walking forward, strafing, the other shoulder, a burst
            MgBelt.MaxSway = 0f; yield return new WaitForSeconds(1.0f); L($"{key}: standing still 1 s - the belt swung up to {MgBelt.MaxSway * 1000f:F1} mm");
            MgBelt.MaxSway = 0f; pc.moveInput = new Vector2(0f, 1f); yield return new WaitForSeconds(1.2f);
            L($"{key}: walking forward 1.2 s - the belt swung up to {MgBelt.MaxSway * 1000f:F1} mm"); yield return Snap($"{key}_walk.png");
            MgBelt.MaxSway = 0f; pc.moveInput = new Vector2(1f, 0f); yield return new WaitForSeconds(0.5f); pc.moveInput = new Vector2(-1f, 0f); yield return new WaitForSeconds(0.5f); pc.moveInput = Vector2.zero;
            L($"{key}: strafing right then left - up to {MgBelt.MaxSway * 1000f:F1} mm");
            yield return new WaitForSeconds(0.8f);
            MgBelt.MaxSway = 0f; wc.supportShoulder = true; yield return new WaitForSeconds(0.35f); yield return Snap($"{key}_to_left_shoulder.png"); yield return new WaitForSeconds(0.6f);
            L($"{key}: to the left shoulder - up to {MgBelt.MaxSway * 1000f:F1} mm");
            MgBelt.MaxSway = 0f; wc.supportShoulder = false; yield return new WaitForSeconds(0.9f);
            L($"{key}: back to the right - up to {MgBelt.MaxSway * 1000f:F1} mm");
            MgBelt.MaxSway = 0f; MgBelt.Steps = 0; MgBelt.MaxShift = 0f; int m0 = wc.weapons[3].mag;
            wc.fireHeld = true; yield return new WaitForSeconds(0.25f); Macro(gun, vc, new Vector3(0.26f * GunFactory.GpmgInfo(mk).feedSide, 0.10f, 0.20f), new Vector3(0.03f * GunFactory.GpmgInfo(mk).feedSide, 0.03f, 0.13f), 32f, $"{key}_belt_firing.png");
            yield return new WaitForSeconds(0.45f); wc.fireHeld = false;
            yield return new WaitForSeconds(0.5f);
            L($"{key}: burst of {m0 - wc.weapons[3].mag} rounds: {MgBelt.Steps} links drawn in (furthest pull {MgBelt.MaxShift * 1000f:F1} mm), swung up to {MgBelt.MaxSway * 1000f:F1} mm");

            // running out
            wc.weapons[3].mag = 5; yield return new WaitForSeconds(0.3f);
            int shown = belt.GetComponentsInChildren<Transform>(false).Count(t => t.name.StartsWith("belt round "));
            L($"{key}: 5 rounds left - {shown} rounds shown"); Macro(gun, vc, new Vector3(0.26f * GunFactory.GpmgInfo(mk).feedSide, 0.10f, 0.20f), new Vector3(0.03f * GunFactory.GpmgInfo(mk).feedSide, 0.03f, 0.13f), 32f, $"{key}_belt_5left.png");
            wc.weapons[3].mag = 2; yield return new WaitForSeconds(0.3f);

            // the reload, frame by frame
            wc.reloadPressed = true; yield return null; yield return null;
            float[] at = { 0.20f, 0.42f, 0.56f, 0.60f, 0.655f, 0.69f, 0.74f, 0.90f };
            if (mk == 1 || mk == 2 || mk == 3) at = new[] { 0.12f, 0.33f, 0.50f, 0.64f, 0.69f, 0.74f, 0.78f, 0.84f };
            foreach (float u in at)
            {
                while (wc.Reloading && wc.ReloadU < u) yield return null;
                var rh = wc.View.PalmDebug();
                L($"{key} reload u {wc.ReloadU:F3}: belt {belt.mode} lay {belt.layK:F2} seat {belt.seatK:F2}, rounds shown {belt.GetComponentsInChildren<Transform>(false).Count(t => t.name.StartsWith("belt round "))}; hand {rh}");
                yield return Snap($"{key}_reload_{u:F2}.png");
                Macro(gun, vc, new Vector3(0.24f * GunFactory.GpmgInfo(mk).feedSide, 0.20f, 0.05f), new Vector3(0.02f * GunFactory.GpmgInfo(mk).feedSide, 0.04f, 0.12f), 40f, $"{key}_reload_{u:F2}_macro.png");
            }
            while (wc.Reloading) yield return null;
            yield return new WaitForSeconds(0.4f);
            L($"{key}: after the reload {wc.weapons[3].mag} rounds; shown {belt.GetComponentsInChildren<Transform>(false).Count(t => t.name.StartsWith("belt round "))}, mode {belt.mode}");
        }
        L($"\nBeltProbe done. errors {errors}");
        Finish();
    }

    void Finish() { Application.logMessageReceivedThreaded -= OnLog; log?.Close(); Application.Quit(); }
}
