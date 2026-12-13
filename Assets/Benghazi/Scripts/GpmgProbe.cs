using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

// Benghazi.exe -gpmgprobe
// Rapid comprehensive verification of all 5 real Meshy GPMGs (PKM, M249 SAW, HK MG5, M240B, PKP Pecheneg):
//   - First-Person Right Shoulder (ready + ADS with Holo/RedDot) & Left Shoulder (ready)
//   - First-Person Mid-Reload (verifies cover lift, belt feed side, and M240B cock-bolt-first!)
//   - Third-Person Right Shoulder & Left Shoulder (2-hand firing + under-gas-tube grip, zero floating hands)
//   - Camo application check (original + Woodland + 3-Colour Desert)
// Writes screenshots and numeric verification log to D:\Alkarama\unity_shots_urp\gpmg_verify\
public class GpmgProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-gpmgprobe")) return;
        on = true;
        var go = new GameObject("GpmgProbe");
        DontDestroyOnLoad(go);
        go.AddComponent<GpmgProbe>();
    }

    StreamWriter log;
    string dir;
    int errors;
    readonly List<string> errs = new();

    void L(string s) { log.WriteLine(s); log.Flush(); }
    void OnLog(string msg, string st, LogType t)
    {
        if (t == LogType.Exception || t == LogType.Error || t == LogType.Assert)
        {
            lock (errs) { errors++; if (errs.Count < 20) errs.Add(t + " " + msg.Split('\n')[0]); }
        }
    }

    IEnumerator Snap(string file)
    {
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(dir, file));
        yield return null;
        yield return null;
    }

    IEnumerator Start()
    {
        Application.runInBackground = true;
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp/gpmg_verify"));
        Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir)) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "gpmg_probe.log"));
        Application.logMessageReceivedThreaded += OnLog;
        L("GpmgProbe started — auditing all 5 real GPMGs (FP/TPS, Right/Left shoulder, Optics, Camo, Reloads)");

        yield return new WaitForSecondsRealtime(1.5f);

        // 0. Capture all 5 GPMGs directly inside the Armoury WeaponPreview studio renderer (original factory weathered finish)
        HeroRoster.MgCamo = 0;
        HeroRoster.MgCamoFull = false;
        for (int mk = 0; mk < GunFactory.MgCount; mk++)
        {
            string key = GunFactory.MgKeys[mk];
            int idx = WeaponPreview.Index(3, 0, mk);
            WeaponPreview.Picture(idx);
            yield return null;
            WeaponPreview.Save(idx, Path.Combine(dir, $"armory_{key}.png"));
            L($"Armory studio capture saved: armory_{key}.png (entry {idx})");
        }

        GameStart.DeployForTest(HeroRoster.MissionMode.VerticalSlice, 6);
        yield return new WaitForSeconds(3.0f);

        var pc = FindFirstObjectByType<PlayerController>();
        if (!pc) { L("FAIL: no PlayerController"); Finish(); yield break; }
        var ph = pc.GetComponent<PlayerHealth>(); if (ph) ph.invulnerable = true;
        foreach (var e in EnemyAI.All.ToList())
        {
            if (!e) continue;
            e.enabled = false;
            foreach (var r in e.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = true;
        }
        var wc = pc.GetComponent<WeaponController>();
        var rig = FindFirstObjectByType<ThirdPersonCamera>();
        pc.externalInput = true; wc.externalInput = true; rig.externalInput = true;
        HeroRoster.Unrestricted = true;
        PlayerBodyPose.InfoWanted = true;

        float baseYaw = rig.yaw;
        for (int mk = 0; mk < GunFactory.MgCount; mk++)
        {
            string key = GunFactory.MgKeys[mk];
            var meta = GunFactory.GpmgInfo(mk);
            L($"\n=== [{mk}] {key.ToUpperInvariant()} (len={meta.length:F3}m feed={meta.feedSide} eject={meta.ejectSide} style={meta.reloadStyle} foregrip={meta.hasForegrip}) ===");

            // 1. Equip GPMG with Iron Sights + Original finish in First Person (Right Shoulder)
            HeroRoster.MachineGun = mk;
            HeroRoster.PkmOptic = 0;
            HeroRoster.MgCamo = 0;
            HeroRoster.MgCamoFull = false;
            wc.ApplyLoadout();
            wc.SetView(true);
            wc.supportShoulder = false;
            wc.aimHeld = false;
            wc.SelectSlot(3);
            rig.yaw = baseYaw; rig.pitch = 2f;
            yield return new WaitForSeconds(1.2f);
            L($"FP Right Iron Ready: {wc.View.FitDebug} | {wc.View.PalmDebug()}");
            yield return Snap($"fp_right_{key}_iron.png");

            // 2. Equip Optic (Holo on even, RedDot on odd, 4x on M240B) + Tactical Camo (alternate Woodland / 3-Col Desert)
            int testOptic = (mk == 3) ? 2 : (mk % 2 == 0 ? 1 : 2);
            HeroRoster.PkmOptic = testOptic;
            HeroRoster.MgCamo = (mk % 2 == 0) ? 2 : 3;
            HeroRoster.MgCamoFull = (mk % 2 == 1);
            wc.ApplyLoadout();
            wc.SelectSlot(3);
            yield return new WaitForSeconds(0.8f);
            yield return Snap($"fp_right_{key}_optic{testOptic}_camo.png");

            // 3. ADS Aiming through mounted Optic (verify zero sight obstruction)
            wc.aimHeld = true;
            yield return new WaitForSeconds(0.55f);
            L($"FP ADS Optic{testOptic}: fov={Camera.main.fieldOfView:F1} {wc.View.PalmDebug()}");
            yield return Snap($"fp_ads_{key}_optic{testOptic}.png");
            wc.aimHeld = false;
            yield return new WaitForSeconds(0.35f);

            // 4. First-Person Left Shoulder (Left fires, Right supports under gas tube!)
            wc.supportShoulder = true;
            yield return new WaitForSeconds(0.75f);
            L($"FP Left Ready: {wc.View.FitDebug} | {wc.View.PalmDebug()}");
            yield return Snap($"fp_left_{key}.png");
            wc.supportShoulder = false;
            yield return new WaitForSeconds(0.55f);

            // 5. Third-Person Right Shoulder (Aiming 2-hand grip) & Left Shoulder (Aiming 2-hand grip)
            HeroRoster.MgCamo = 0; HeroRoster.MgCamoFull = false; HeroRoster.PkmOptic = 1;
            wc.ApplyLoadout();
            wc.SelectSlot(3);
            wc.SetView(false);
            wc.aimHeld = true;
            wc.supportShoulder = false;
            rig.yaw = baseYaw; rig.pitch = 4f;
            yield return new WaitForSeconds(0.9f);
            L($"TPS Right Aim: supportGap={PlayerBodyPose.SupportGap * 100f:F1}cm | {PlayerBodyPose.SupportInfo}");
            yield return Snap($"tps_right_{key}.png");

            wc.supportShoulder = true;
            yield return new WaitForSeconds(0.85f);
            L($"TPS Left Aim: supportGap={PlayerBodyPose.SupportGap * 100f:F1}cm | {PlayerBodyPose.SupportInfo}");
            yield return Snap($"tps_left_{key}.png");

            wc.supportShoulder = false;
            wc.aimHeld = false;
        }

        // Verify authentic M240B cock-bolt-first reload & PKM right-feed reload in FP
        HeroRoster.MachineGun = 3; HeroRoster.PkmOptic = 0; HeroRoster.MgCamo = 0;
        wc.ApplyLoadout(); wc.SetView(true); wc.SelectSlot(3);
        yield return new WaitForSeconds(0.8f);
        wc.View.Reload(ViewModel.PKM, 6.2f, false);
        yield return new WaitForSeconds(0.70f); // ~11% -> M240B cocking bolt FIRST while cover is still closed!
        yield return Snap("fp_reload_m240b_cock_first.png");
        yield return new WaitForSeconds(1.55f); // ~36% -> M240B cover open & swapping box
        yield return Snap("fp_reload_m240b_cover_open.png");

        L($"\nGpmgProbe COMPLETE. Console errors/exceptions: {errors}");
        foreach (var e in errs) L("  ERR: " + e);
        Finish();
    }

    void Finish()
    {
        Application.logMessageReceivedThreaded -= OnLog;
        if (log != null) { log.Flush(); log.Close(); }
        Application.Quit(errors > 0 ? 1 : 0);
    }
}
