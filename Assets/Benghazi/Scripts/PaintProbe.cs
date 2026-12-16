using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

// Benghazi.exe -paintprobe [-painttag before|after]
// (15 Dec 2026, owner: "polish the metals and the edges, bring out the detail and the elegance, take away the black spots,
//  polish the desert metallic paint of the HK MG5 and the HK416, HK417 and SCAR-H") the four desert guns' paint, seen:
//   - each in the armoury's studio light
//   - each in the hands in the world's light, and a close camera beside it (the receiver from the right, from the left
//     and over the top), so a patch or a dark spot shows at the size it has to the eye
// Writes D:\Alkarama\beltwork\paint_<tag>\ (pictures and paint_probe.log).
public class PaintProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-paintprobe")) return;
        on = true; var go = new GameObject("PaintProbe"); DontDestroyOnLoad(go); go.AddComponent<PaintProbe>();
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
        var cl = System.Environment.GetCommandLineArgs(); int ti = System.Array.IndexOf(cl, "-painttag"); string tag = ti >= 0 && ti + 1 < cl.Length ? cl[ti + 1] : "now";
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../beltwork/paint_" + tag)); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir)) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "paint_probe.log")); Application.logMessageReceivedThreaded += OnLog;
        yield return new WaitForSecondsRealtime(1.5f);

        HeroRoster.MgCamo = 0; HeroRoster.MgCamoFull = false;
        var rifles = new[] { (6, "hk416"), (7, "hk417"), (8, "scarh") };
        foreach (var (k, key) in rifles) { int idx = WeaponPreview.Index(0, 0, k); WeaponPreview.Picture(idx); yield return null; WeaponPreview.Save(idx, Path.Combine(dir, $"studio_{key}.png")); }
        { int idx = WeaponPreview.Index(3, 0, 2); WeaponPreview.Picture(idx); yield return null; WeaponPreview.Save(idx, Path.Combine(dir, "studio_hk_mg5.png")); }
        // (15 Dec 2026, Docs/weapons/mg5-replica-brief.md) the MG5 on the turntable from several sides, square to it, plain and
        // in a camouflage (the full coat, then the furniture only) - to be set beside the photographs
        foreach (var (pat, full, tg) in new[] { (0, false, "plain"), (1, true, "camo1full"), (1, false, "camo1") })
        {
            HeroRoster.MgCamo = pat; HeroRoster.MgCamoFull = full;
            int idx = WeaponPreview.Index(3, 0, 2); WeaponPreview.Picture(idx); yield return null; yield return null;
            foreach (var (yaw, pitch, nm) in new[] { (0f, 0f, "y0"), (90f, 0f, "y90"), (180f, 0f, "y180"), (270f, 0f, "y270"), (-35f, -12f, "q1"), (145f, -12f, "q2") })
            { WeaponPreview.Save(idx, Path.Combine(dir, $"mg5_{tg}_{nm}.png"), yaw, pitch, 0f); yield return null; }
        }
        HeroRoster.MgCamo = 0; HeroRoster.MgCamoFull = false;

        GameStart.DeployForTest(HeroRoster.MissionMode.VerticalSlice, 6);
        yield return new WaitForSeconds(3.0f);
        var pc = FindFirstObjectByType<PlayerController>(); if (!pc) { L("FAIL no player"); Finish(); yield break; }
        var ph = pc.GetComponent<PlayerHealth>(); if (ph) ph.invulnerable = true;
        foreach (var e in EnemyAI.All.ToList()) { if (!e) continue; e.enabled = false; foreach (var r in e.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = true; }
        var wc = pc.GetComponent<WeaponController>(); var rig = FindFirstObjectByType<ThirdPersonCamera>();
        pc.externalInput = true; wc.externalInput = true; rig.externalInput = true; HeroRoster.Unrestricted = true;
        rig.pitch = 2f;

        for (int g = 0; g < 4; g++)
        {
            string key = g < 3 ? rifles[g].Item2 : "hk_mg5";
            if (g < 3) { HeroRoster.Rifle = rifles[g].Item1; } else { HeroRoster.MachineGun = 2; HeroRoster.PkmOptic = 0; }
            wc.ApplyLoadout(); wc.SetView(true); wc.SelectSlot(g < 3 ? 0 : 3);
            yield return new WaitForSeconds(1.4f);
            var vc = wc.View.ViewCamera.transform;
            yield return Snap($"fp_{key}.png");
            // the receiver from its right, from the left over it, and the top - the eye's side of the gun in the hands
            Macro(vc, new Vector3(0.30f, -0.10f, 0.40f), new Vector3(0.07f, -0.15f, 0.42f), 30f, $"macro_{key}_right.png");
            Macro(vc, new Vector3(-0.16f, 0.02f, 0.20f), new Vector3(0.07f, -0.14f, 0.45f), 30f, $"macro_{key}_left.png");
            Macro(vc, new Vector3(0.05f, 0.10f, 0.20f), new Vector3(0.07f, -0.13f, 0.52f), 34f, $"macro_{key}_top.png");
            if (g == 3)
            {
                // (15 Dec 2026) the MG5's charging handle on its stem in the wall's slot, from the right behind it and from above
                var h = FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.name == "Bolt" && t.gameObject.activeInHierarchy).OrderBy(t => (t.position - vc.position).sqrMagnitude).FirstOrDefault();      // (the handle's node in the hands: the nearest the eye)
                if (h) L($"hk_mg5: bolt node {(h.position - vc.position).magnitude:F3} m from the eye, layer {h.gameObject.layer}, holds: {string.Join(", ", h.GetComponentsInChildren<Transform>(true).Skip(1).Select(t => t.name))}");
                if (h) { var at = vc.InverseTransformPoint(h.position); Macro(vc, at + new Vector3(0.11f, 0.03f, -0.08f), at, 22f, "macro_hk_mg5_handle.png"); Macro(vc, at + new Vector3(0.03f, 0.12f, 0.01f), at, 22f, "macro_hk_mg5_handle_top.png"); }
                else L("hk_mg5: no handle found");
                // (16 Dec 2026) the MG5 at night, bare and through the NVG (the brief's day and night pair), then back to the hour it was
                int hour0 = TimeOfDay.Current;
                TimeOfDay.Set(4, true); yield return new WaitForSeconds(2.5f); yield return Snap("fp_hk_mg5_night.png");
                TimeOfDay.SetNvg(true); yield return new WaitForSeconds(1.5f); yield return Snap("fp_hk_mg5_nvg.png");
                TimeOfDay.SetNvg(false); TimeOfDay.Set(hour0, true); yield return new WaitForSeconds(1.5f);
                L($"hk_mg5: night and NVG pictures taken (back to {TimeOfDay.Name})");
            }
            L($"{key}: pictures taken");
        }
        // the MG5 in each camouflage, the full coat (over its steel and its optic) and the furniture only: the pattern laid
        // by the place on the gun (GunCamo.GpmgPlaceMap), not by the sheet's islands
        var camos = new[] { (1, true), (2, true), (3, true), (4, true), (1, false) };
        foreach (var (pat, full) in camos)
        {
            HeroRoster.MgCamo = pat; HeroRoster.MgCamoFull = full; HeroRoster.PkmOptic = 1;
            float t0 = Time.realtimeSinceStartup; wc.ApplyLoadout(); wc.SetView(true); wc.SelectSlot(3); float ms = (Time.realtimeSinceStartup - t0) * 1000f;
            yield return new WaitForSeconds(1.4f);
            var vc = wc.View.ViewCamera.transform; string tg = $"camo{pat}{(full ? "full" : "")}";
            yield return Snap($"{tg}_fp.png");
            Macro(vc, new Vector3(0.30f, -0.10f, 0.40f), new Vector3(0.07f, -0.15f, 0.42f), 30f, $"{tg}_right.png");
            Macro(vc, new Vector3(-0.16f, 0.02f, 0.20f), new Vector3(0.07f, -0.14f, 0.45f), 30f, $"{tg}_left.png");
            L($"MG5 camo {pat} full {full}: built in {ms:F0} ms (camo sheets made so far {GunFactory.SkinTexturesMade}, {GunFactory.SkinMs:F0} ms)");
        }
        HeroRoster.MgCamo = 0; HeroRoster.MgCamoFull = false; HeroRoster.PkmOptic = 0;
        L($"PaintProbe done. errors {errors}");
        Finish();
    }

    void Finish() { Application.logMessageReceivedThreaded -= OnLog; log?.Close(); Application.Quit(); }
}
