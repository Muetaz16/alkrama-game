using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// The three things the graphics audit had not measured (graphics roadmap, 15 Dec 2026). -gfxbench, with -difficulty
// <level> so the stage starts with its enemies as in play (no menu), writes to unity_shots_hdrp/gfxbench/:
//   1. stutter: 90 s of play - walking, sprinting, strafing, turning, firing bursts, enemies alive - every frame's time
//      with the CPU and GPU time of FrameTimingManager, and a garbage collection noted on the frame it happened; the
//      p50 / p95 / p99 / p99.9 / worst and each hitch over 33.3 ms with what was going on. Vsync as the player has it.
//   2. 1440p and 4K: the camera rendered into a 1920x1080, a 2560x1440 and a 3840x2160 target for each quality tier, the
//      GPU time of 120 frames each (vsync off), one picture each (the screen here is 1920x1200).
//   3. edge shimmer: for each tier the camera pans at 0.75 deg/s for 3 s and 180 frames of the screen's middle
//      (480x270) are saved; Tools/shimmer.py makes the video and measures the flicker on the edges.
// -noplay and -noshimmer leave out parts 1 and 3 (for an A/B of the GPU time alone, with -noprobes / -nodecals).
public class GfxBench : MonoBehaviour
{
    string dir; StreamWriter log;
    readonly FrameTiming[] ft = new FrameTiming[1];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (!System.Environment.CommandLine.Contains("-gfxbench") || !FindFirstObjectByType<PlayerController>()) return;
        var go = new GameObject("GfxBench"); DontDestroyOnLoad(go); go.AddComponent<GfxBench>();
    }

    IEnumerator Start()
    {
        Application.runInBackground = true;
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, Application.isEditor ? "../../unity_shots_hdrp/gfxbench" : "../../../unity_shots_hdrp/gfxbench"));
        Directory.CreateDirectory(dir);
        log = new StreamWriter(Path.Combine(dir, "gfxbench.log"));
        while (GameStart.MenuOpen || Time.timeSinceLevelLoad < 6f) yield return null;
        yield return new WaitForSecondsRealtime(3f);
        log.WriteLine($"{SystemInfo.graphicsDeviceName}, {SystemInfo.processorType}, window {Screen.width}x{Screen.height}, tier {GraphicsQuality.Current} ({GraphicsQuality.Name}), vsync {QualitySettings.vSyncCount}, target fps {Application.targetFrameRate}, {HdrOutput.Status}");
        log.Flush();
        if (!System.Environment.CommandLine.Contains("-noplay")) yield return Play();
        yield return Resolutions();
        if (!System.Environment.CommandLine.Contains("-noshimmer")) yield return Shimmer();
        log.WriteLine(ReflectionProbeRig.Instance ? ReflectionProbeRig.Instance.Line() : "reflection probes off");
        log.WriteLine($"decal marks placed: {DecalMarks.Placed}, decals {(DecalMarks.Ready() ? "on" : "off")}");
        log.WriteLine("done"); log.Close();
        Application.Quit();
    }

    // ---------------------------------------------------------------- 1. stutter in play
    IEnumerator Play()
    {
        var pc = FindFirstObjectByType<PlayerController>(); var wc = pc.GetComponent<WeaponController>(); var cam = FindFirstObjectByType<ThirdPersonCamera>();
        pc.externalInput = true; if (wc) wc.externalInput = true; if (cam) cam.externalInput = true;
        var health = pc.GetComponent<PlayerHealth>(); if (health) health.invulnerable = true;      // (the enemies fight as in play; a death would reload the stage and end the run)
        var frames = new List<(float t, float dt, float cpu, float gpu, bool gc, string what)>();
        int gc0 = System.GC.CollectionCount(0);
        float t0 = Time.realtimeSinceStartup, dur = 90f;
        string what = "";
        while (Time.realtimeSinceStartup - t0 < dur)
        {
            float t = Time.realtimeSinceStartup - t0; int ph = (int)(t / 3f) % 6;
            // a soldier's minute and a half: walk, sprint, strafe, turn, stop and fire, crouch
            Vector2 mv = ph switch { 0 => new Vector2(0, 1), 1 => new Vector2(0, 1), 2 => new Vector2(1, 0.3f), 3 => new Vector2(-1, 0), 4 => Vector2.zero, _ => new Vector2(0, -0.6f) };
            pc.moveInput = mv; pc.sprint = ph == 1; pc.crouch = ph == 5;
            if (cam) cam.lookDelta = new Vector2((ph == 3 ? 70f : ph == 2 ? -40f : 12f) * Time.unscaledDeltaTime, Mathf.Sin(t * 0.7f) * 6f * Time.unscaledDeltaTime);
            if (wc) { wc.fireHeld = ph == 4 && (t % 3f) < 1.2f; wc.aimHeld = ph == 4; if (ph == 0 && (t % 3f) < 0.05f && t > 40f) wc.reloadPressed = true; }
            what = (ph switch { 0 => "walk", 1 => "sprint", 2 => "strafe+turn", 3 => "fast turn", 4 => "aim+fire", _ => "crouch back" }) + $", {EnemyAI.All.Count} enemies";
            yield return null;
            FrameTimingManager.CaptureFrameTimings();
            float cpu = -1, gpu = -1;
            if (FrameTimingManager.GetLatestTimings(1, ft) > 0) { cpu = (float)ft[0].cpuMainThreadFrameTime; gpu = (float)ft[0].gpuFrameTime; }
            int g = System.GC.CollectionCount(0); bool gcHit = g != gc0; gc0 = g;
            frames.Add((t, Time.unscaledDeltaTime * 1000f, cpu, gpu, gcHit, what));
        }
        pc.moveInput = Vector2.zero; pc.sprint = pc.crouch = false; if (wc) { wc.fireHeld = wc.aimHeld = false; }
        var dts = frames.Select(f => f.dt).OrderBy(x => x).ToList();
        float P(float q) => dts[Mathf.Clamp(Mathf.CeilToInt(q * dts.Count) - 1, 0, dts.Count - 1)];
        var hitches = frames.Where(f => f.dt > 33.3f).ToList();
        var gpuOk = frames.Where(f => f.gpu > 0).Select(f => f.gpu).OrderBy(x => x).ToList();
        log.WriteLine($"PLAY {frames.Count} frames in {dur:F0} s ({frames.Count / dur:F1} fps): frame p50 {P(0.5f):F2} ms, p95 {P(0.95f):F2}, p99 {P(0.99f):F2}, p99.9 {P(0.999f):F2}, worst {dts[^1]:F1}; " +
                      $"GPU p50 {(gpuOk.Count > 0 ? gpuOk[gpuOk.Count / 2] : -1):F2} ms p99 {(gpuOk.Count > 0 ? gpuOk[(int)(gpuOk.Count * 0.99f)] : -1):F2}; hitches > 33.3 ms: {hitches.Count}, of them with a GC: {hitches.Count(h => h.gc)}; GCs in all: {frames.Count(f => f.gc)}");
        foreach (var h in hitches.Take(40)) log.WriteLine($"  hitch at {h.t:F2} s: {h.dt:F1} ms (CPU {h.cpu:F1}, GPU {h.gpu:F1}){(h.gc ? ", GC" : "")} - {h.what}");
        using (var csv = new StreamWriter(Path.Combine(dir, "play_frames.csv")))
        {
            csv.WriteLine("t,dt_ms,cpu_ms,gpu_ms,gc,what");
            foreach (var f in frames) csv.WriteLine($"{f.t:F3},{f.dt:F2},{f.cpu:F2},{f.gpu:F2},{(f.gc ? 1 : 0)},{f.what}");
        }
        log.Flush();
    }

    // ---------------------------------------------------------------- 2. 1080p / 1440p / 4K
    IEnumerator Resolutions()
    {
        var cam = Camera.main; if (!cam) { log.WriteLine("RES: no main camera"); yield break; }
        int vs = QualitySettings.vSyncCount, tf = Application.targetFrameRate, tier0 = GraphicsQuality.Current;
        var sizes = new[] { (1920, 1080), (2560, 1440), (3840, 2160) };
        // a quiet street for the GPU alone: the enemies taken out (their AI is CPU time that would hide the GPU's), the
        // player still, looking along the Corniche at the city; vsync off, so the wall time of a frame is the slower of
        // the two - and FrameTimingManager has no GPU time for a camera drawing into a texture
        foreach (var en in EnemyAI.All.ToArray()) if (en) Destroy(en.gameObject);
        var sp = FindFirstObjectByType<EnemySpawner>(); if (sp) sp.enabled = false;
        var pc = FindFirstObjectByType<PlayerController>(); var tpc = FindFirstObjectByType<ThirdPersonCamera>();
        if (pc) { pc.externalInput = true; pc.moveInput = Vector2.zero; pc.sprint = pc.crouch = false; var h = pc.GetComponent<PlayerHealth>(); if (h) h.invulnerable = true; }
        if (tpc) { tpc.externalInput = true; tpc.lookDelta = Vector2.zero; }
        yield return new WaitForSecondsRealtime(2f);
        for (int q = 0; q < 4; q++)
        {
            GraphicsQuality.Set(q, false, false); QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
            yield return new WaitForSecondsRealtime(1f);
            {   // the screen itself, for scale: wall and GPU time at the window's size
                double g = 0; int gn = 0; float wl = 0;
                for (int i = 0; i < 120; i++)
                {
                    yield return null; wl += Time.unscaledDeltaTime; FrameTimingManager.CaptureFrameTimings();
                    if (FrameTimingManager.GetLatestTimings(1, ft) > 0 && ft[0].gpuFrameTime > 0) { g += ft[0].gpuFrameTime; gn++; }
                }
                log.WriteLine($"RES tier {q} ({GraphicsQuality.Name}) screen {Screen.width}x{Screen.height}: GPU {(gn > 0 ? g / gn : -1):F2} ms, wall {wl / 120f * 1000f:F2} ms");
            }
            foreach (var (w, h) in sizes)
            {
                var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = $"bench {w}x{h}" };
                cam.targetTexture = rt;
                for (int i = 0; i < 30; i++) yield return null;
                double gpu = 0, cpu = 0; int n = 0; float wall = 0;
                for (int i = 0; i < 120; i++)
                {
                    yield return null; wall += Time.unscaledDeltaTime;
                    FrameTimingManager.CaptureFrameTimings();
                    if (FrameTimingManager.GetLatestTimings(1, ft) > 0 && ft[0].gpuFrameTime > 0) { gpu += ft[0].gpuFrameTime; cpu += ft[0].cpuMainThreadFrameTime; n++; }
                }
                var asset = UniversalRenderPipeline.asset;
                log.WriteLine($"RES tier {q} ({GraphicsQuality.Name}) {w}x{h}: GPU {(n > 0 ? gpu / n : -1):F2} ms, CPU main {(n > 0 ? cpu / n : -1):F2} ms, wall {wall / 120f * 1000f:F2} ms, render scale {asset.renderScale:F2}, upscaler {asset.upscalingFilter}, MSAA {asset.msaaSampleCount}");
                yield return new WaitForEndOfFrame();
                var prev = RenderTexture.active; RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply(); RenderTexture.active = prev;
                cam.targetTexture = null;
                if (q == 3 || (w == 3840)) File.WriteAllBytes(Path.Combine(dir, $"res_t{q}_{w}x{h}.jpg"), tex.EncodeToJPG(92));
                Destroy(tex); rt.Release(); Destroy(rt);
                log.Flush();
            }
        }
        GraphicsQuality.Set(tier0, false, false); QualitySettings.vSyncCount = vs; Application.targetFrameRate = tf;
    }

    // ---------------------------------------------------------------- 3. edge shimmer
    IEnumerator Shimmer()
    {
        var cam = FindFirstObjectByType<ThirdPersonCamera>(); var pc = FindFirstObjectByType<PlayerController>();
        if (!cam || !pc) yield break;
        pc.externalInput = true; cam.externalInput = true; pc.moveInput = Vector2.zero;
        int tier0 = GraphicsQuality.Current, vs = QualitySettings.vSyncCount, tf = Application.targetFrameRate;
        foreach (var en in EnemyAI.All.ToArray()) if (en) en.gameObject.SetActive(false);      // nobody walks through the frames
        for (int q = 0; q < 4; q++)
        {
            GraphicsQuality.Set(q, false, false); QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60;
            yield return new WaitForSecondsRealtime(1.5f);
            string sub = Path.Combine(dir, $"shimmer_t{q}"); Directory.CreateDirectory(sub);
            int W = 480, H = 270, x0 = (Screen.width - W) / 2, y0 = (Screen.height - H) / 2;
            for (int i = 0; i < 180; i++)
            {
                cam.lookDelta = new Vector2(0.75f / 60f, 0);
                yield return new WaitForEndOfFrame();
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(x0, y0, W, H), 0, 0); tex.Apply();
                File.WriteAllBytes(Path.Combine(sub, $"f{i:D3}.png"), tex.EncodeToPNG()); Destroy(tex);
            }
            cam.lookDelta = Vector2.zero;
            log.WriteLine($"SHIMMER tier {q} ({GraphicsQuality.Name}): 180 frames of {W}x{H} at the screen's middle, pan 0.75 deg/s, AA {UniversalRenderPipeline.asset.msaaSampleCount}x MSAA, upscaler {UniversalRenderPipeline.asset.upscalingFilter}, scale {UniversalRenderPipeline.asset.renderScale:F2}");
            log.Flush();
        }
        GraphicsQuality.Set(tier0, false, false); QualitySettings.vSyncCount = vs; Application.targetFrameRate = tf;
    }
}
