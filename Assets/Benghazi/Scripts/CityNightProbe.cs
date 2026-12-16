using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

// Benghazi.exe -citynight: the streets of the whole city by their lamps. Deploys as the menu does (and says at what hour the stage began,
// which must be the dawn), then stands in ten streets spread over the city, each looking down its longest clear line, by night, at dawn
// and at sunrise: ../unity_shots_urp/city_<street>_<time>.png, and in citynight.log what each frame costs there (GPU and CPU, vsync off).
public class CityNightProbe : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (!System.Environment.CommandLine.Contains("-citynight") || FindFirstObjectByType<CityNightProbe>()) return;
        var go = new GameObject("CityNightProbe"); DontDestroyOnLoad(go); go.AddComponent<CityNightProbe>();
    }
    StreamWriter log; Camera cam; PlayerController pc; bool forcing; Vector3 from, at;
    void L(string s) { log.WriteLine(s); log.Flush(); }
    void OnEnable() { RenderPipelineManager.beginCameraRendering += Force; }
    void OnDisable() { RenderPipelineManager.beginCameraRendering -= Force; }
    void Force(ScriptableRenderContext ctx, Camera c)
    {
        if (!forcing || c != cam) return;
        cam.transform.position = from; cam.transform.LookAt(at); cam.fieldOfView = 65f; var vm = pc.GetComponent<WeaponController>().View; if (vm) vm.visible = false;
    }
    IEnumerator Start()
    {
        string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp")); Directory.CreateDirectory(dir); log = new StreamWriter(Path.Combine(dir, "citynight.log"));
        yield return new WaitForSecondsRealtime(1.5f);
        GameStart.DeployForTest(HeroRoster.MissionMode.FreeAssault); yield return new WaitForSecondsRealtime(3f);
        L($"the stage began at: {TimeOfDay.Current} (dawn is {TimeOfDay.Fajr}) - {(TimeOfDay.Current == TimeOfDay.Fajr ? "PASS" : "FAIL")}");
        cam = Camera.main; pc = FindFirstObjectByType<PlayerController>(); var lamps = FindFirstObjectByType<NightLamps>(); var rig = FindFirstObjectByType<ThirdPersonCamera>();
        pc.externalInput = true; pc.GetComponent<WeaponController>().externalInput = true; if (rig) rig.externalInput = true; var ph = pc.GetComponent<PlayerHealth>(); if (ph) ph.invulnerable = true;
        foreach (var sp in FindObjectsByType<EnemySpawner>(FindObjectsSortMode.None)) sp.enabled = false;
        foreach (var e in FindObjectsByType<EnemyAI>(FindObjectsSortMode.None)) e.gameObject.SetActive(false);
        if (!lamps) { L("no NightLamps in the scene - FAIL"); log.Close(); Application.Quit(); yield break; }

        var ps = lamps.lights.Where(l => l).Select(l => l.transform.position).ToList(); var views = new List<(Vector3 from, Vector3 at)>(); var chosen = new List<Vector3> { pc.transform.position };
        while (views.Count < 10 && ps.Count > 0)
        {
            var p = ps.OrderByDescending(q => chosen.Min(c => (c - q).sqrMagnitude)).First(); ps.Remove(p); chosen.Add(p);
            if (!Physics.Raycast(p + Vector3.down * 0.4f, Vector3.down, out var g, 15f, ~0, QueryTriggerInteraction.Ignore)) continue;
            var eye = new Vector3(p.x, g.point.y + 1.7f, p.z); float best = 0f; var dir2 = Vector3.forward; float[] clear = new float[48];
            for (int i = 0; i < 48; i++) { var d = Quaternion.Euler(0, i * 7.5f, 0) * Vector3.forward; clear[i] = Physics.SphereCast(eye, 0.15f, d, out var h, 120f, ~0, QueryTriggerInteraction.Ignore) ? h.distance : 120f; if (clear[i] > best) { best = clear[i]; dir2 = d; } }
            if (best < 12f) continue;
            // (from 2 m out along it, so the wall the lamp hangs on is not the picture)
            var f = eye + dir2 * 2f; views.Add((f, f + dir2 * 20f));
        }
        L($"{lamps.lights.Length} lamps; {views.Count} streets"); QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; forcing = true; var ft = new FrameTiming[1];
        foreach (var (t, name) in new[] { (4, "night"), (TimeOfDay.Fajr, "dawn"), (TimeOfDay.Sunrise, "sunrise") })
        {
            TimeOfDay.Set(t); yield return new WaitForSecondsRealtime(4f);
            for (int v = 0; v < views.Count; v++)
            {
                from = views[v].from; at = views[v].at; yield return new WaitForSecondsRealtime(2f);      // (the eye settles)
                var gpu = new List<double>(); var cpu = new List<double>(); int n = 0; float t0 = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - t0 < 1.5f) { FrameTimingManager.CaptureFrameTimings(); if (FrameTimingManager.GetLatestTimings(1, ft) > 0) { if (ft[0].gpuFrameTime > 0) gpu.Add(ft[0].gpuFrameTime); cpu.Add(ft[0].cpuMainThreadFrameTime); } n++; yield return null; }
                gpu.Sort(); cpu.Sort(); yield return new WaitForEndOfFrame(); var tex = ScreenCapture.CaptureScreenshotAsTexture(); File.WriteAllBytes(Path.Combine(dir, $"city_{v}_{name}.png"), tex.EncodeToPNG()); Destroy(tex);
                L($"{name} street {v} at {from}: GPU {(gpu.Count > 0 ? gpu[gpu.Count / 2] : 0):F2} ms, CPU main {(cpu.Count > 0 ? cpu[cpu.Count / 2] : 0):F2} ms, {n / 1.5f:F0} fps, {lamps.lights.Count(l => l && l.enabled)} lamps lit");
            }
        }
        L("done"); log.Close(); Application.Quit();
    }
}
