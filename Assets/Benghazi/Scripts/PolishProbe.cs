using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

// Benghazi.exe -polishprobe [-polishtag before|after]: the new vehicles and the street pack as the game draws them, close
// and in the street, for the polish pass (owner, Dec 2026). Writes ../unity_shots_urp/polish_<tag>/polish.log and *.png:
//   vehicles    the KPV and the ZU-23-2 technicals in their four liveries, the BTR and the sports-car bomb set out on the
//               Corniche: three-quarter at noon, sunset and dawn; close on the gun and on the front wheel arch at noon
//   street      every kind of the street pack found in the city: close at noon and at sunset; the mast from its roof
//   wide        the Corniche with all of it in, at noon, sunset and dawn
//   facts       for every renderer of them: light and reflection probe use, shadow casting; each piece's gap to the ground;
//               every picture's burnt (> 0.95) and black (< 0.03) share; the frame time over 5 s; console errors
public class PolishProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-polishprobe")) return;
        on = true; var go = new GameObject("PolishProbe"); DontDestroyOnLoad(go); go.AddComponent<PolishProbe>();
    }

    static readonly string[] Pack = { "barrel_a", "barrel_blue_rusty", "barrier_a", "barrier_damaged", "bus_wreck_rusty", "car_accent_burnt", "car_burnt",
        "car_destroyed", "car_old_scrap", "car_opel_white_wrecked", "car_suv_wrecked", "container", "container_rusty", "container_rusty_3", "pickup_wrecked",
        "rubble", "sandbags", "telecom_tower", "van_dirty", "van_old" };

    StreamWriter log; string dir; Camera cam; PlayerController pc; int errors, warnings; readonly List<string> msgs = new();
    const int W = 1600, H = 900;
    void L(string s) { log.WriteLine($"{Time.realtimeSinceStartup:F1}  {s}"); log.Flush(); }
    void OnLog(string m, string st, LogType t)
    {
        if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) { errors++; lock (msgs) msgs.Add("ERROR " + m.Split('\n')[0]); }
        else if (t == LogType.Warning) { warnings++; lock (msgs) msgs.Add("WARNING " + m.Split('\n')[0]); }
    }
    bool forcing; Vector3 fFrom, fAt; float fFov = 50f;
    void OnEnable() { RenderPipelineManager.beginCameraRendering += Force; Application.logMessageReceivedThreaded += OnLog; }
    void OnDisable() { RenderPipelineManager.beginCameraRendering -= Force; Application.logMessageReceivedThreaded -= OnLog; }
    WeaponController wcx;
    void Force(ScriptableRenderContext ctx, Camera c)
    {
        if (!forcing || c != cam) return;
        cam.transform.position = fFrom; cam.transform.LookAt(fAt); cam.fieldOfView = fFov;
        var vm = wcx ? wcx.View : null; if (vm) vm.visible = false;          // (the first-person rifle out of the pictures)
    }

    // the camera held where it is wanted while the eye (TimeOfDay's exposure) settles, then one frame drawn without the HUD
    IEnumerator Shot(string file, Vector3 from, Vector3 at, float fov = 40f, float settle = 0.8f)
    {
        ThirdPersonCamera.Hold = true; fFrom = from; fAt = at; fFov = fov; forcing = true;
        float t0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t0 < settle) yield return null;
        yield return new WaitForEndOfFrame();
        var rt = RenderTexture.GetTemporary(W, H, 24, RenderTextureFormat.ARGB32); var keep = cam.targetTexture;
        cam.targetTexture = rt; cam.Render(); cam.targetTexture = keep;
        var tex = new Texture2D(W, H, TextureFormat.RGB24, false); var was = RenderTexture.active; RenderTexture.active = rt;
        tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = was; RenderTexture.ReleaseTemporary(rt);
        File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG());
        var px = tex.GetPixels32(); int burnt = 0, black = 0, n = 0;
        for (int i = 0; i < px.Length; i += 5) { float l = (0.2126f * px[i].r + 0.7152f * px[i].g + 0.0722f * px[i].b) / 255f; n++; if (l > 0.95f) burnt++; else if (l < 0.03f) black++; }
        Destroy(tex);
        L($"{file}: burnt {100f * burnt / n:F1} %, black {100f * black / n:F1} %");
        forcing = false; ThirdPersonCamera.Hold = false; yield return null;
    }

    static Bounds BoundsOf(GameObject g)
    {
        var rs = g.GetComponentsInChildren<Renderer>().Where(r => r.enabled && !(r is ParticleSystemRenderer)).ToArray();
        if (rs.Length == 0) return new Bounds(g.transform.position, Vector3.one);
        var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds); return b;
    }
    string Facts(GameObject g)
    {
        var rs = g.GetComponentsInChildren<Renderer>(true).Where(r => !(r is ParticleSystemRenderer)).ToArray();
        int lp = rs.Count(r => r.lightProbeUsage != LightProbeUsage.Off), rp = rs.Count(r => r.reflectionProbeUsage != ReflectionProbeUsage.Off);
        int sh = rs.Count(r => r.shadowCastingMode != ShadowCastingMode.Off), two = rs.Count(r => r.shadowCastingMode == ShadowCastingMode.TwoSided);
        var mats = rs.SelectMany(r => r.sharedMaterials).Where(m => m).Distinct().ToArray();
        string ms = string.Join("; ", mats.Take(4).Select(m => $"{m.name} [{m.shader.name.Replace("Universal Render Pipeline/", "")}" +
            (m.HasProperty("_Smoothness") ? $" sm {m.GetFloat("_Smoothness"):F2}" : "") + (m.HasProperty("_Metallic") ? $" mt {m.GetFloat("_Metallic"):F2}" : "") +
            (m.HasProperty("_BumpScale") ? $" bump {m.GetFloat("_BumpScale"):F2}" : "") + (m.HasProperty("_OcclusionStrength") && m.IsKeywordEnabled("_OCCLUSIONMAP") ? $" ao {m.GetFloat("_OcclusionStrength"):F2}" : "") +
            (m.IsKeywordEnabled("_DETAIL_MULX2") ? " detail" : "") + (m.enableInstancing ? " inst" : "") + "]"));
        return $"{rs.Length} renderers, light probes {lp}, reflection probes {rp}, shadows {sh} (two-sided {two}); {ms}";
    }
    // how far the lowest of the piece is over what lies under it (the middle and four corners of its footprint)
    static string Gap(GameObject g)
    {
        var b = BoundsOf(g); var gaps = new List<float>();
        foreach (var o in new[] { Vector2.zero, new Vector2(-0.35f, -0.35f), new Vector2(0.35f, -0.35f), new Vector2(-0.35f, 0.35f), new Vector2(0.35f, 0.35f) })
        {
            var p = new Vector3(b.center.x + o.x * b.size.x, b.min.y + 0.02f, b.center.z + o.y * b.size.z);
            var hits = Physics.RaycastAll(p + Vector3.up * 0.5f, Vector3.down, 3f, ~(1 << 2), QueryTriggerInteraction.Ignore).Where(h => !h.collider.transform.IsChildOf(g.transform)).OrderBy(h => h.distance).ToArray();
            if (hits.Length > 0) gaps.Add(b.min.y - hits[0].point.y);
        }
        return gaps.Count == 0 ? "no ground found" : $"lowest {b.min.y:F2} m, ground under it {gaps.Min() * 100:F0}..{gaps.Max() * 100:F0} cm below";
    }

    Vector3 Ground(Vector3 p) => NavMesh.SamplePosition(p, out var h, 6f, NavMesh.AllAreas) ? h.position : p;
    // a side of the piece a camera can stand and see it from: of eight ways round, the first whose line to it is open
    Vector3 OpenSide(Bounds b, float dist, float h, Vector3 prefer)
    {
        for (int k = 0; k < 8; k++)
        {
            var d = Quaternion.Euler(0, k * 45f, 0) * prefer; var c = b.center + d * dist; c.y = b.min.y + h;
            var at = b.center; if (Physics.Linecast(c, at, out var hit, ~(1 << 2), QueryTriggerInteraction.Ignore) && (hit.point - at).magnitude > b.extents.magnitude * 0.9f + 0.3f) continue;
            if (Physics.CheckSphere(c, 0.25f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
            return c;
        }
        var c0 = b.center + prefer * dist; c0.y = b.min.y + h; return c0;
    }

    IEnumerator Start()
    {
        string tag = "now"; var a = System.Environment.GetCommandLineArgs(); for (int i = 0; i < a.Length - 1; i++) if (a[i] == "-polishtag") tag = a[i + 1];
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp/polish_" + tag)); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "polish.log"));
        yield return new WaitForSecondsRealtime(1.2f);
        Loc.Set(Loc.Lang.Arabic);
        HeroRoster.Mode = HeroRoster.MissionMode.FreeAssault; Difficulty.Set(Difficulty.Level.Advanced, "polishprobe");
        GameStart.DeployForTest(HeroRoster.MissionMode.FreeAssault);
        yield return new WaitForSecondsRealtime(3.0f);
        cam = Camera.main; pc = FindFirstObjectByType<PlayerController>(); var wc = pc.GetComponent<WeaponController>(); wcx = wc; var ph = pc.GetComponent<PlayerHealth>();
        var rig = FindFirstObjectByType<ThirdPersonCamera>();
        pc.externalInput = true; if (wc) wc.externalInput = true; if (rig) rig.externalInput = true; if (ph) ph.invulnerable = true;
        foreach (var sp in FindObjectsByType<EnemySpawner>(FindObjectsSortMode.None)) sp.enabled = false;
        var threats = EnemyThreats.Instance; if (threats) threats.enabled = false;
        errors = warnings = 0; lock (msgs) msgs.Clear();
        L($"tag {tag}; {SystemInfo.graphicsDeviceName}; reflection probes in the scene {FindObjectsByType<ReflectionProbe>(FindObjectsSortMode.None).Length}, light probes baked {(LightmapSettings.lightProbes ? LightmapSettings.lightProbes.count : 0)}");
        var me = pc.transform; var F = Vector3.ProjectOnPlane(me.forward, Vector3.up).normalized; var R = Vector3.Cross(Vector3.up, F);

        // ---------------------------------------------------------------- the vehicles set out
        var shown = new List<(string name, GameObject go, Transform gun, Vector3 fwd)>();
        // along the Corniche ahead of him, two files 8 m apart, 9 m between trucks (across it, the first ones stood in the sea);
        // a place is taken only where the walkable ground is under it within 1 m
        Vector3 line0 = me.position + F * 12f;
        int slot = 0;
        Vector3 Slot()
        {
            for (int tries = 0; tries < 40; tries++, slot++)
            {
                var want = line0 + F * (slot / 2) * 9f + R * ((slot % 2) * 2 - 1) * 4f;
                if (NavMesh.SamplePosition(want, out var h, 1.0f, NavMesh.AllAreas) && !Physics.CheckBox(h.position + Vector3.up * 1.4f, new Vector3(1.4f, 1.0f, 3.6f), Quaternion.LookRotation(F), ~(1 << 2), QueryTriggerInteraction.Ignore))
                { slot++; return h.position; }
            }
            return Ground(line0);
        }
        for (int tw = 0; tw < 2; tw++)
            for (int kind = 0; kind < 4; kind++)
            {
                var go = new GameObject($"{(tw == 1 ? "zu23" : "kpv")} livery {kind}"); go.transform.SetPositionAndRotation(Slot(), Quaternion.LookRotation(F));
                TechnicalModel.ForceKind = kind; var b = TechnicalModel.Build(go.transform, tw == 1); TechnicalModel.ForceKind = -1;
                shown.Add((go.name, go, b.cradle ? b.cradle : b.muzzleA, F));
            }
        {
            var go = new GameObject("btr"); go.transform.SetPositionAndRotation(Slot(), Quaternion.LookRotation(F));
            var b = GunFactory.Btr(go.transform); shown.Add(("btr", go, b.cradle ? b.cradle : b.turret, F));
        }
        var sport = Resources.Load<GameObject>("Vehicles/CarBombSport");
        if (sport)
        {
            var go = Instantiate(sport); go.name = "carbomb_sport"; go.transform.SetPositionAndRotation(Slot(), Quaternion.LookRotation(F));
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) mb.enabled = false;
            foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true)) rb.isKinematic = true;
            shown.Add(("carbomb_sport", go, null, F));
        }
        yield return new WaitForSeconds(1.0f);
        L($"vehicles: {(GunFactory.MeshyBuilt > 0 ? "the Meshy models" : "the drawn ones")} ({GunFactory.MeshyBuilt} built)");
        foreach (var s in shown) L($"  {s.name}: {Facts(s.go)}; {Gap(s.go)}");

        // the men out of it (an enemy left from the deployment stood in front of a truck firing)
        // (hidden and stilled, not switched off: a switched-off Enemy cannot start the coroutines others call on it - two console errors)
        foreach (var e in FindObjectsByType<EnemyAI>(FindObjectsSortMode.None)) { e.enabled = false; foreach (var r in e.GetComponentsInChildren<Renderer>()) r.enabled = false; foreach (var c in e.GetComponentsInChildren<Collider>()) c.enabled = false; }
        foreach (int k in new[] { 1, 3, 0 })
        {
            TimeOfDay.Set(k, true); yield return new WaitForSeconds(0.8f);
            string tn = TimeOfDay.Presets[k].name.ToLower();
            var sunT = RenderSettings.sun; var toSunV = sunT ? Vector3.ProjectOnPlane(-sunT.transform.forward, Vector3.up).normalized : R;
            foreach (var s in shown)
            {
                if (k != 1 && s.name.Contains("livery") && !s.name.EndsWith(" 0")) continue;
                foreach (var o in shown) o.go.SetActive(o.go == s.go);          // each alone in its pictures
                yield return null;
                var b = BoundsOf(s.go); var fw = s.fwd; var side = Vector3.Cross(Vector3.up, fw);
                if (Vector3.Dot(side, toSunV) < 0) side = -side;                    // the side the sun is on
                float d = Mathf.Max(b.extents.x, b.extents.z) * 2.1f + 1.5f;
                yield return Shot($"veh_{s.name.Replace(' ', '_')}_{tn}.png", b.center + (fw * 0.75f + side * 0.66f).normalized * d + Vector3.up * 0.6f, b.center, 38f);
                if (k != 1 || (s.name.Contains("livery") && !s.name.EndsWith(" 0"))) continue;
                // close: the gun (the middle of the barrel, from the side and a little over), and the front wheel arch
                if (s.gun)
                {
                    // the cradle's own renderers' middle: the barrels and receiver, seen from the side, a little over
                    var gb = BoundsOf(s.gun.gameObject); var gp = gb.center;
                    yield return Shot($"veh_{s.name.Split(' ')[0]}_gun_close.png", gp + side * (gb.extents.magnitude + 1.0f) + Vector3.up * 0.5f + fw * 0.3f, gp, 34f);
                }
                var arch = b.center + fw * b.extents.z * 0.62f + side * b.extents.x * 0.9f; arch.y = b.min.y + 0.55f;
                yield return Shot($"veh_{s.name.Split(' ')[0]}_arch_close.png", arch + side * 1.7f + fw * 0.6f + Vector3.up * 0.35f, arch, 40f);
            }
            foreach (var o in shown) o.go.SetActive(true); yield return null;
            yield return Shot($"wide_corniche_{tn}.png", me.position + Vector3.up * 2.2f - F * 6f - R * 3f, line0 + F * 4f, 60f, 1.2f);
        }

        // ---------------------------------------------------------------- the street pack
        var all = FindObjectsByType<LODGroup>(FindObjectsSortMode.None);
        var found = new List<(string kind, GameObject g)>();
        foreach (var kind in Pack)
        {
            var g = all.Select(l => l.gameObject).Where(o => o.name == kind || o.name.StartsWith(kind + "(") || o.name.StartsWith("pack " + kind + " ") || o.name == "pack " + kind || (kind == "telecom_tower" && o.name.Contains("telecom")))
                       .OrderBy(o => (o.transform.position - me.position).sqrMagnitude).FirstOrDefault();
            if (g) found.Add((kind, g)); else L($"  {kind}: not found in the city");
        }
        L($"street pack: {found.Count} of {Pack.Length} kinds found");
        foreach (var (kind, g) in found) L($"  {kind} ({g.name}): {Facts(g)}; {Gap(g)}");
        foreach (int k in new[] { 1, 3 })
        {
            TimeOfDay.Set(k, true); yield return new WaitForSeconds(0.8f);
            string tn = TimeOfDay.Presets[k].name.ToLower();
            var sun = RenderSettings.sun; var toSun = sun ? Vector3.ProjectOnPlane(-sun.transform.forward, Vector3.up).normalized : F;
            foreach (var (kind, g) in found)
            {
                var b = BoundsOf(g);
                if (kind == "telecom_tower")
                {
                    var top = new Vector3(b.center.x, b.max.y, b.center.z);
                    yield return Shot($"street_{kind}_{tn}.png", OpenSide(b, 10f, 1.6f, Quaternion.Euler(0, 40, 0) * toSun), b.center + Vector3.up * b.extents.y * 0.2f, 55f);
                    if (k == 1) yield return Shot($"street_{kind}_top_close.png", top + (Quaternion.Euler(0, 40, 0) * toSun) * 3.5f - Vector3.up * 1.6f, top - Vector3.up * 1.2f, 40f);
                    continue;
                }
                float d = Mathf.Max(b.extents.x, b.extents.z) * 2.0f + 1.4f;
                // from the sunny side a little round, so lit faces and their edges both show (sunset: the low light along it)
                var c = OpenSide(b, d, Mathf.Clamp(b.size.y * 0.9f + 0.6f, 1.2f, 2.2f), Quaternion.Euler(0, 35, 0) * toSun);
                yield return Shot($"street_{kind}_{tn}.png", c, b.center, 40f);
                if (k == 1 && (kind == "barrier_damaged" || kind == "car_burnt" || kind == "container" || kind == "barrel_a" || kind == "car_opel_white_wrecked"))
                    yield return Shot($"street_{kind}_macro.png", b.center + (c - b.center).normalized * Mathf.Max(1.2f, b.extents.magnitude * 0.9f) + Vector3.up * 0.1f, b.center, 34f);
            }
        }

        // ---------------------------------------------------------------- the cost
        TimeOfDay.Set(2, true); yield return new WaitForSeconds(0.8f);
        QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
        fFrom = me.position + Vector3.up * 1.75f - F * 2.5f; fAt = line0 + F * 30f; fFov = 55f; forcing = true; ThirdPersonCamera.Hold = true;
        yield return new WaitForSecondsRealtime(1.0f);
        var dts = new List<float>(); float t1 = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t1 < 5f) { yield return null; dts.Add(Time.unscaledDeltaTime * 1000f); }
        dts.Sort(); L($"frame time over the vehicles and down the Corniche (afternoon, vsync off): mean {dts.Average():F2} ms, median {dts[dts.Count / 2]:F2}, 95th {dts[(int)(dts.Count * 0.95f)]:F2} ms over {dts.Count} frames");
        // what the polish costs, in this same run: two-sided shadows back to one side and the detail grit off, then on again
        // (timings between two runs of the game wander 4.4..8 ms on this machine; within one run they can be compared)
        var two = FindObjectsByType<Renderer>(FindObjectsSortMode.None).Where(r => r.shadowCastingMode == ShadowCastingMode.TwoSided).ToList();
        var det = FindObjectsByType<Renderer>(FindObjectsSortMode.None).SelectMany(r => r.sharedMaterials).Where(m => m && m.IsKeywordEnabled("_DETAIL_MULX2")).Distinct().ToList();
        IEnumerator Measure(string what)
        {
            yield return new WaitForSecondsRealtime(1.0f);
            var d2 = new List<float>(); float t2 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t2 < 5f) { yield return null; d2.Add(Time.unscaledDeltaTime * 1000f); }
            d2.Sort(); L($"  {what}: mean {d2.Average():F2} ms, median {d2[d2.Count / 2]:F2}, 95th {d2[(int)(d2.Count * 0.95f)]:F2} ms");
        }
        foreach (var r in two) r.shadowCastingMode = ShadowCastingMode.On; foreach (var m in det) m.DisableKeyword("_DETAIL_MULX2");
        yield return Measure($"without the polish's costs ({two.Count} two-sided shadows one-sided, grit off on {det.Count} materials)");
        foreach (var r in two) r.shadowCastingMode = ShadowCastingMode.TwoSided; foreach (var m in det) m.EnableKeyword("_DETAIL_MULX2");
        yield return Measure("with them again");
        foreach (var r in two) r.shadowCastingMode = ShadowCastingMode.On;
        yield return Measure("two-sided shadows alone off");
        foreach (var r in two) r.shadowCastingMode = ShadowCastingMode.TwoSided;
        forcing = false; ThirdPersonCamera.Hold = false;
        L($"texture memory: {Texture.currentTextureMemory / (1024f * 1024f):F0} MB now, {Texture.desiredTextureMemory / (1024f * 1024f):F0} MB wanted");
        lock (msgs) { L($"console: {errors} errors, {warnings} warnings {(errors == 0 ? "PASS" : "FAIL")}"); foreach (var m in msgs.Distinct().Take(20)) L("  " + m); }
        L("done"); log.Close();
        Application.Quit();
    }
}
