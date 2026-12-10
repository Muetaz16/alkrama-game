using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

// Benghazi.exe -vfxprobe [-vfxtag before|after]: the smoke and the fire as the game draws them (Round 4 VFX, Dec 2026).
// Writes ../unity_shots_urp/vfx_<tag>/vfx.log and *.png:
//   columns     the nearest smoke column over the city's ruins from the Corniche, and the skyline with several, at noon,
//               sunset and midnight; one close on a column's foot
//   blasts      a grenade, an RPG / BTR round and a car bomb going off 16 m ahead (afternoon): at 0.15, 1.2 and 4.5 s, and
//               the car bomb at 1.5 s and 4 s too; the live particles at each
//   car fire    the nearest burning car, three-quarter from 7 m, noon and midnight
//   cost        the frame with four columns, the burning car and a live car-bomb blast in the picture, vsync off, and the
//               same with every smoke and fire renderer switched off - the difference is what they cost, within one run;
//               the particles alive; console errors and warnings (any shader or particle complaint is listed)
public class VfxProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-vfxprobe")) return;
        on = true; var go = new GameObject("VfxProbe"); DontDestroyOnLoad(go); go.AddComponent<VfxProbe>();
    }

    StreamWriter log; string dir; Camera cam; PlayerController pc; int errors, warnings; readonly List<string> msgs = new();
    const int W = 1600, H = 900;
    void L(string s) { log.WriteLine($"{Time.realtimeSinceStartup:F1}  {s}"); log.Flush(); }
    void OnLog(string m, string st, LogType t)
    {
        if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) { errors++; lock (msgs) msgs.Add("ERROR " + m.Split('\n')[0]); }
        else if (t == LogType.Warning) { warnings++; lock (msgs) msgs.Add("WARNING " + m.Split('\n')[0]); }
    }
    bool forcing; Vector3 fFrom, fAt; float fFov = 50f; WeaponController wcx;
    void OnEnable() { RenderPipelineManager.beginCameraRendering += Force; Application.logMessageReceivedThreaded += OnLog; }
    void OnDisable() { RenderPipelineManager.beginCameraRendering -= Force; Application.logMessageReceivedThreaded -= OnLog; }
    void Force(ScriptableRenderContext ctx, Camera c)
    {
        if (!forcing || c != cam) return;
        cam.transform.position = fFrom; cam.transform.LookAt(fAt); cam.fieldOfView = fFov;
        var vm = wcx ? wcx.View : null; if (vm) vm.visible = false;
    }
    void Aim(Vector3 from, Vector3 at, float fov) { ThirdPersonCamera.Hold = true; fFrom = from; fAt = at; fFov = fov; forcing = true; }

    // one frame as the screen shows it (post-processing and all), with the live particles counted
    IEnumerator Grab(string file)
    {
        yield return new WaitForEndOfFrame();
        var tex = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG()); Destroy(tex);
        L($"{file}: particles alive {Alive()}");
    }
    static int Alive() => FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None).Sum(p => p.particleCount);
    IEnumerator Shot(string file, Vector3 from, Vector3 at, float fov, float settle = 1.0f)
    {
        Aim(from, at, fov); float t0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t0 < settle) yield return null;
        yield return Grab(file);
    }

    IEnumerator Start()
    {
        string tag = "now"; var a = System.Environment.GetCommandLineArgs(); for (int i = 0; i < a.Length - 1; i++) if (a[i] == "-vfxtag") tag = a[i + 1];
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp/vfx_" + tag)); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "vfx.log"));
        yield return new WaitForSecondsRealtime(1.2f);
        Loc.Set(Loc.Lang.Arabic);
        HeroRoster.Mode = HeroRoster.MissionMode.FreeAssault; Difficulty.Set(Difficulty.Level.Advanced, "vfxprobe");
        GameStart.DeployForTest(HeroRoster.MissionMode.FreeAssault);
        yield return new WaitForSecondsRealtime(3.0f);
        cam = Camera.main; pc = FindFirstObjectByType<PlayerController>(); var wc = pc.GetComponent<WeaponController>(); wcx = wc; var ph = pc.GetComponent<PlayerHealth>();
        var rig = FindFirstObjectByType<ThirdPersonCamera>();
        pc.externalInput = true; if (wc) wc.externalInput = true; if (rig) rig.externalInput = true; if (ph) ph.invulnerable = true;
        foreach (var sp in FindObjectsByType<EnemySpawner>(FindObjectsSortMode.None)) sp.enabled = false;
        var threats = EnemyThreats.Instance; if (threats) threats.enabled = false;
        foreach (var e in FindObjectsByType<EnemyAI>(FindObjectsSortMode.None)) { e.enabled = false; foreach (var r in e.GetComponentsInChildren<Renderer>()) r.enabled = false; foreach (var c in e.GetComponentsInChildren<Collider>()) c.enabled = false; }
        CombatFx.ShakeScale = 0f;
        errors = warnings = 0; lock (msgs) msgs.Clear();
        var me = pc.transform; var eye = me.position + Vector3.up * 1.7f;
        var F = Vector3.ProjectOnPlane(me.forward, Vector3.up).normalized; var R = Vector3.Cross(Vector3.up, F);
        L($"tag {tag}; {SystemInfo.graphicsDeviceName}; HDR {cam.allowHDR}; player at {me.position:F0}");

        // ---------------------------------------------------------------- the columns over the ruins
        var atm = FindFirstObjectByType<Atmosphere>();
        var cols = atm ? atm.smoke.OrderBy(s => (s - me.position).sqrMagnitude).ToArray() : new Vector3[0];
        L($"smoke columns {cols.Length}; nearest {(cols.Length > 0 ? Vector3.Distance(cols[0], me.position) : -1):F0} m");
        if (cols.Length > 0)
        {
            var c0 = cols[0]; var flat = Vector3.ProjectOnPlane(c0 - me.position, Vector3.up); float dist = flat.magnitude;
            var from = eye; var midSky = c0 + Vector3.up * 22f;
            // the skyline: as many columns as stand within 50 deg of the nearest one's bearing
            var dirC = flat.normalized; var skyAt = eye + dirC * 200f + Vector3.up * 30f;
            foreach (int k in new[] { 1, 3, 4 })
            {
                TimeOfDay.Set(k, true); yield return new WaitForSecondsRealtime(1.0f);
                string tn = TimeOfDay.Presets[k].name.ToLower();
                float fov = Mathf.Clamp(2f * Mathf.Atan(38f / Mathf.Max(dist, 20f)) * Mathf.Rad2Deg, 20f, 55f);
                yield return Shot($"column_{tn}.png", from, midSky, fov, 1.6f);
                yield return Shot($"skyline_{tn}.png", from, skyAt, 60f, 0.6f);
            }
            // close on its foot (noon): from 40 m off, on the side towards the player
            TimeOfDay.Set(1, true); yield return new WaitForSecondsRealtime(0.8f);
            var near = c0 - dirC * 40f; near.y = c0.y + 4f;
            yield return Shot("column_foot_noon.png", near, c0 + Vector3.up * 8f, 50f, 1.2f);
            TimeOfDay.Set(3, true); yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot("column_foot_sunset.png", near, c0 + Vector3.up * 8f, 50f, 1.2f);
        }

        // ---------------------------------------------------------------- the blasts
        TimeOfDay.Set(2, true); yield return new WaitForSecondsRealtime(0.8f);
        var at = me.position + F * 16f + Vector3.up * 20f;
        if (Physics.Raycast(at, Vector3.down, out var gh, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) at = gh.point; else at.y = me.position.y;
        var bFrom = eye - F * 2f + R * 1.5f; var bAt = at + Vector3.up * 3.5f;
        foreach (var (name, power) in new[] { ("grenade", 1f), ("rpg", 1.6f), ("carbomb", 2.6f) })
        {
            Aim(bFrom, bAt, 55f); yield return new WaitForSecondsRealtime(1.0f);
            float t0 = Time.realtimeSinceStartup; CombatFx.Explosion(at, power);
            var times = name == "carbomb" ? new[] { 0.15f, 1.2f, 1.5f, 4f, 4.5f } : new[] { 0.15f, 1.2f, 4.5f };
            foreach (var t in times)
            {
                while (Time.realtimeSinceStartup - t0 < t - 0.02f) yield return null;
                yield return Grab($"blast_{name}_{t:F2}s.png");
            }
            while (Time.realtimeSinceStartup - t0 < 16f) yield return null;      // the next one on a clear street
        }

        // ---------------------------------------------------------------- a burning car
        var fires = FindObjectsByType<CarFire>(FindObjectsSortMode.None).OrderBy(f => (f.transform.position - me.position).sqrMagnitude).ToArray();
        L($"burning cars {fires.Length}");
        Vector3 carAt = Vector3.zero;
        if (fires.Length > 0)
        {
            // the nearest one that can be seen from 7 m off, three-quarter on (not from inside a wall)
            Transform car = fires[0].transform; Vector3 side = Vector3.forward, cFrom = Vector3.zero; bool clear = false;
            foreach (var f in fires.Take(8))
            {
                foreach (var s in new[] { 1f, -1f })
                foreach (var fw in new[] { 0.7f, -0.7f })
                {
                    var t = f.transform; var sd = Vector3.ProjectOnPlane(t.right * s + t.forward * fw, Vector3.up).normalized;
                    var at0 = t.position + Vector3.up * 0.8f; var fr = at0 + sd * 7f + Vector3.up * 0.9f;
                    if (Physics.CheckSphere(fr, 0.4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    if (Physics.Raycast(fr, (at0 - fr).normalized, out var lh, Vector3.Distance(fr, at0) - 2.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    car = t; side = sd; cFrom = fr; clear = true; break;
                }
                if (clear) break;
            }
            carAt = car.position + Vector3.up * 0.8f; if (!clear) cFrom = carAt + side * 7f + Vector3.up * 0.9f;
            L($"car fire shot: {car.name} at {Vector3.Distance(car.position, me.position):F0} m, clear view {clear}");
            foreach (int k in new[] { 1, 3, 4 })
            {
                TimeOfDay.Set(k, true); yield return new WaitForSecondsRealtime(0.8f);
                yield return Shot($"carfire_{TimeOfDay.Presets[k].name.ToLower()}.png", cFrom, carAt + Vector3.up * 1.4f, 50f, 1.0f);
            }
            yield return Shot("carfire_close_midnight.png", carAt + side * 3.2f + Vector3.up * 0.2f, carAt + Vector3.up * 0.6f, 55f, 0.8f);
        }

        // ---------------------------------------------------------------- the cost
        TimeOfDay.Set(2, true); yield return new WaitForSecondsRealtime(0.8f);
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        // four columns in the picture (the skyline), the burning car moved into the near foreground, a car bomb going off
        if (cols.Length > 0)
        {
            var dirC = Vector3.ProjectOnPlane(cols[0] - me.position, Vector3.up).normalized;
            Aim(eye, eye + dirC * 200f + Vector3.up * 25f, 65f); yield return null; yield return null;
            if (fires.Length > 0) { var ft = fires[0].transform; ft.position = me.position + dirC * 12f + Vector3.Cross(Vector3.up, dirC) * 3f; }
            int inView = cols.Count(c => { var v = cam.WorldToViewportPoint(c + Vector3.up * 20f); return v.z > 0 && v.x > 0 && v.x < 1 && v.y > 0 && v.y < 1; });
            L($"columns in the cost picture: {inView} (of {cols.Length})");
        }
        yield return new WaitForSecondsRealtime(1.0f);
        var vfx = FindObjectsByType<ParticleSystemRenderer>(FindObjectsSortMode.None).Where(r => IsSmokeOrFire(r)).ToList();
        IEnumerator Measure(string what, bool blast)
        {
            if (blast) CombatFx.Explosion(me.position + dirOr(cols, me) * 22f, 2.6f);
            yield return new WaitForSecondsRealtime(0.3f);
            var d = new List<float>(); float t2 = Time.realtimeSinceStartup; int peak = 0;
            while (Time.realtimeSinceStartup - t2 < 5f) { yield return null; d.Add(Time.unscaledDeltaTime * 1000f); peak = Mathf.Max(peak, Alive()); }
            d.Sort(); L($"  {what}: mean {d.Average():F2} ms, median {d[d.Count / 2]:F2}, 95th {d[(int)(d.Count * 0.95f)]:F2} ms over {d.Count} frames; particles alive up to {peak}");
        }
        yield return Grab("cost_view.png");
        foreach (var r in vfx) r.enabled = false;
        yield return Measure($"smoke and fire OFF ({vfx.Count} renderers)", true);
        yield return new WaitForSecondsRealtime(10f);
        vfx = FindObjectsByType<ParticleSystemRenderer>(FindObjectsSortMode.None).Where(r => IsSmokeOrFire(r)).ToList();
        foreach (var r in vfx) r.enabled = true;
        yield return Measure("smoke and fire ON", true);
        yield return new WaitForSecondsRealtime(10f);
        foreach (var r in vfx) r.enabled = false;
        yield return Measure("smoke and fire OFF again", true);
        yield return new WaitForSecondsRealtime(10f);
        foreach (var r in vfx) r.enabled = true;
        yield return Measure("smoke and fire ON again", true);
        forcing = false; ThirdPersonCamera.Hold = false;
        L($"texture memory: {Texture.currentTextureMemory / (1024f * 1024f):F0} MB");
        lock (msgs) { L($"console: {errors} errors, {warnings} warnings {(errors == 0 ? "PASS" : "FAIL")}"); foreach (var m in msgs.Distinct().Take(25)) L("  " + m); }
        L("done"); log.Close();
        Application.Quit();
    }
    static Vector3 dirOr(Vector3[] cols, Transform me) => cols.Length > 0 ? Vector3.ProjectOnPlane(cols[0] - me.position, Vector3.up).normalized : me.forward;
    // the smoke columns, the burning cars, and the blasts' smoke and fire (not the dust, sparks or tracers)
    static bool IsSmokeOrFire(ParticleSystemRenderer r)
    {
        var n = r.gameObject.name.ToLowerInvariant();
        return n.Contains("smoke") || n.Contains("flame") || n.Contains("fire") || n.Contains("plume") || n.Contains("wisp") || n.Contains("ember") || n.Contains("fx soft");
    }
}
