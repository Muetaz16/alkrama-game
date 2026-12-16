using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

// Benghazi.exe -gunsprobe [-gunstag name]
// (16 Dec 2026, owner: "every weapon model matched to the photographs") every NATO rifle and machine gun rebuilt from its full
// source (Tools/blender/gun_hd.py): both sides and the quarters on the turntable, in the hands, along its own sights, under the
// red dot (its own rear sight off or folded), in a camouflage, and the reload in five pictures.
// Writes D:\Alkarama\beltwork\guns_<tag>\ (pictures and guns_probe.log).
public class GunsProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-gunsprobe")) return;
        on = true; var go = new GameObject("GunsProbe"); DontDestroyOnLoad(go); go.AddComponent<GunsProbe>();
    }

    StreamWriter log; string dir; int errors;
    void L(string s) { log.WriteLine(s); log.Flush(); }
    void OnLog(string msg, string st, LogType t) { if (t == LogType.Exception || t == LogType.Error) { errors++; if (errors < 15) L("ERR " + msg.Split('\n')[0]); } }
    IEnumerator Snap(string file) { yield return new WaitForEndOfFrame(); ScreenCapture.CaptureScreenshot(Path.Combine(dir, file)); yield return null; }

    // a picture from a camera placed in the view camera's own space (right, up, forward in metres), looking at a point there
    void Macro(Transform vc, Vector3 from, Vector3 at, float fov, string file)
    {
        var go = new GameObject("macro cam"); var c = go.AddComponent<Camera>();
        go.transform.position = vc.TransformPoint(from); go.transform.rotation = Quaternion.LookRotation(vc.TransformPoint(at) - go.transform.position, vc.up);
        c.fieldOfView = fov; c.nearClipPlane = 0.005f; c.farClipPlane = 300f;
        var rt = new RenderTexture(1600, 1000, 24); c.targetTexture = rt; c.Render();
        RenderTexture.active = rt; var tx = new Texture2D(1600, 1000, TextureFormat.RGB24, false); tx.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0); tx.Apply();
        File.WriteAllBytes(Path.Combine(dir, file), tx.EncodeToPNG());
        RenderTexture.active = null; c.targetTexture = null; Destroy(rt); Destroy(tx); Destroy(go);
    }

    IEnumerator Start()
    {
        Application.runInBackground = true;
        var cl = System.Environment.GetCommandLineArgs(); int ti = System.Array.IndexOf(cl, "-gunstag"); string tag = ti >= 0 && ti + 1 < cl.Length ? cl[ti + 1] : "now";
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../beltwork/guns_" + tag)); Directory.CreateDirectory(dir);
        log = new StreamWriter(Path.Combine(dir, "guns_probe.log")); Application.logMessageReceivedThreaded += OnLog;
        yield return new WaitForSecondsRealtime(1.5f);
        GameStart.DeployForTest(HeroRoster.MissionMode.VerticalSlice, 6);
        yield return new WaitForSeconds(3.0f);
        var pc = FindFirstObjectByType<PlayerController>(); if (!pc) { L("FAIL no player"); Finish(); yield break; }
        var ph = pc.GetComponent<PlayerHealth>(); if (ph) ph.invulnerable = true;
        foreach (var e in EnemyAI.All.ToList()) { if (!e) continue; e.enabled = false; foreach (var r in e.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = true; }
        var wc = pc.GetComponent<WeaponController>(); var rig = FindFirstObjectByType<ThirdPersonCamera>();
        pc.externalInput = true; wc.externalInput = true; rig.externalInput = true; HeroRoster.Unrestricted = true;
        yield return AllGuns(wc, rig);
        Finish();
    }

    IEnumerator AllGuns(WeaponController wc, ThirdPersonCamera rig)
    {
        rig.pitch = -1f;
        for (int n = 0; n < 12; n++)
        {
            bool mg = n >= 7; int kind = mg ? n - 7 : n + 5; string key = mg ? GunFactory.MgKeys[kind] : GunFactory.AkKeys[kind]; { var cl = System.Environment.GetCommandLineArgs(); int oi = System.Array.IndexOf(cl, "-gunsonly"); if (oi >= 0 && oi + 1 < cl.Length && System.Array.IndexOf(cl[oi + 1].Split(','), key) < 0) continue; }
            HeroRoster.RifleOptic = 0; HeroRoster.PkmOptic = 0; HeroRoster.RifleCamo = 0; HeroRoster.RifleCamoFull = false; HeroRoster.MgCamo = 0; HeroRoster.MgCamoFull = false;
            int idx = WeaponPreview.Index(mg ? 3 : 0, 0, kind); WeaponPreview.Picture(idx); yield return null; yield return null;
            foreach (var (yaw, pitch, nm) in new[] { (90f, 0f, "a"), (270f, 0f, "b"), (-35f, -12f, "c"), (145f, -12f, "d") }) { WeaponPreview.Save(idx, Path.Combine(dir, $"{key}_studio_{nm}.png"), yaw, pitch, 0f); yield return null; }
            if (mg) HeroRoster.MachineGun = kind; else HeroRoster.Rifle = kind;
            for (int o = 0; o < 3; o++)
            {
                HeroRoster.RifleOptic = HeroRoster.PkmOptic = o == 1 ? 2 : 0; if (o == 2) { HeroRoster.RifleCamo = HeroRoster.MgCamo = 2; HeroRoster.RifleCamoFull = HeroRoster.MgCamoFull = true; }
                wc.aimHeld = false; wc.ApplyLoadout(); wc.SetView(true); wc.SelectSlot(mg ? 3 : 0); yield return new WaitForSeconds(1.5f);
                var vc = wc.View.ViewCamera.transform; string t = o == 0 ? "iron" : o == 1 ? "dot" : "camo";
                yield return Snap($"{key}_fp_{t}.png");
                if (o == 0) { Macro(vc, new Vector3(-0.16f, 0.02f, 0.20f), new Vector3(0.07f, -0.14f, 0.45f), 30f, $"{key}_left.png"); Macro(vc, new Vector3(0.30f, -0.10f, 0.40f), new Vector3(0.07f, -0.15f, 0.42f), 30f, $"{key}_right.png"); }
                if (o < 2) { wc.aimHeld = true; yield return new WaitForSeconds(0.9f); yield return Snap($"{key}_ads_{t}.png"); wc.aimHeld = false; yield return new WaitForSeconds(0.4f); }
                if (o == 0) { L($"{key}: {wc.View.FitDebug} | {wc.View.PalmDebug()} | {wc.View.HandleDebug()}"); wc.W.mag = 5; wc.W.reserve = 400; { float w0 = Time.time; while (!wc.Reloading && Time.time - w0 < 2f) { wc.reloadPressed = true; yield return null; } } for (int q = 1; q <= 5; q++) { yield return new WaitForSeconds(0.55f); yield return Snap($"{key}_reload_{q}.png"); } yield return new WaitForSeconds(5f); }
            }
        }
        L($"GunsProbe done. errors {errors}");
    }

    void Finish() { Application.logMessageReceivedThreaded -= OnLog; log?.Close(); Application.Quit(); }
}
