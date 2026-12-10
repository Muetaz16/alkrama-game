using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

// Benghazi.exe -wheelprobe: every ground vehicle's wheels (VehicleWheels) on a test course on a slab of road high over
// the town - a ramp up on to a plateau and down again, a bar under the left wheels only, a cross slope, a 10 m turn to
// the left, then backing up. The BTR, the technical and the car bomb's saloon in turn, driven by script at a steady
// pace with the body's root kept level at road height as the walk map's agent keeps it. Measured every frame:
//   the gap     between each tyre's bottom and the ground (+ in the air, - into it), worst of each, where it was
//   the roll    the distance the tyre's turning says against the distance its hub went (1.00: no skating), and its
//               sign when backing
//   the steer   the front wheels' angles in the turn against Ackermann's (the inner wheel further round)
//   the cost    of the component, a vehicle a frame
// Writes ../unity_shots_urp/wheelprobe.log and wheel_*.png.
public class WheelProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-wheelprobe")) return;
        on = true; var go = new GameObject("WheelProbe"); DontDestroyOnLoad(go); go.AddComponent<WheelProbe>();
    }

    StreamWriter log; string dir; int exceptions, fails;
    void L(string s) { log.WriteLine($"{Time.realtimeSinceStartup:F1}  {s}"); log.Flush(); }
    void OnLog(string msg, string st, LogType t)
    {
        if (t == LogType.Exception) { exceptions++; if (exceptions <= 5) L("EXCEPTION " + msg + " | " + st.Split('\n').FirstOrDefault()); }
    }

    IEnumerator Render(string file, Vector3 from, Vector3 at, float fov = 40f)
    {
        yield return new WaitForEndOfFrame();
        var main = Camera.main; GameObject go = null; RenderTexture rt = null; Texture2D tex = null;
        try
        {
            go = new GameObject("probe camera"); var c = go.AddComponent<Camera>(); c.CopyFrom(main); c.fieldOfView = fov; c.enabled = false; c.nearClipPlane = 0.05f; c.farClipPlane = 3000f;
            go.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from));
            rt = new RenderTexture(1600, 900, 24); c.targetTexture = rt; c.Render();
            RenderTexture.active = rt; tex = new Texture2D(1600, 900, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply(); RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG()); c.targetTexture = null;
        }
        catch (System.Exception e) { L($"render {file}: failed ({e.Message})"); }
        if (rt) Destroy(rt); if (tex) Destroy(tex); if (go) Destroy(go);
    }

    Transform show; Material asphalt, ramp;
    GameObject Slab(string name, Vector3 centre, Vector3 size, Quaternion rot, Material m)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = name; g.transform.SetParent(show, false);
        g.transform.localPosition = centre; g.transform.localRotation = rot; g.transform.localScale = size;
        g.GetComponent<Renderer>().sharedMaterial = m; return g;
    }
    /// <summary>A sloping plate from (x0, y0) to (x1, y1) along x, across z0..z1, its top the slope.</summary>
    void Ramp(string name, float x0, float y0, float x1, float y1, float z0, float z1)
    {
        float len = Mathf.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0)), a = Mathf.Atan2(y1 - y0, x1 - x0);
        var n = new Vector3(-Mathf.Sin(a), Mathf.Cos(a), 0);
        Slab(name, new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f) - n * 0.1f, new Vector3(len, 0.2f, z1 - z0), Quaternion.Euler(0, 0, a * Mathf.Rad2Deg), ramp);
    }
    /// <summary>A plate sloping across: height 0 at z0 to h at z1, along x0..x1.</summary>
    void Cross(string name, float x0, float x1, float z0, float z1, float h)
    {
        float w = Mathf.Sqrt((z1 - z0) * (z1 - z0) + h * h), a = Mathf.Atan2(h, z1 - z0);
        var n = new Vector3(0, Mathf.Cos(a), -Mathf.Sin(a));
        Slab(name, new Vector3((x0 + x1) * 0.5f, h * 0.5f, (z0 + z1) * 0.5f) - n * 0.1f, new Vector3(x1 - x0, 0.2f, w), Quaternion.Euler(-a * Mathf.Rad2Deg, 0, 0), ramp);
    }

    IEnumerator Start()
    {
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "wheel_*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "wheelprobe.log"));
        Application.logMessageReceived += OnLog;
        yield return new WaitForSecondsRealtime(1.5f);
        GameStart.DeployForTest(HeroRoster.MissionMode.VerticalSlice, 1);
        yield return new WaitForSeconds(3f);
        var pc = FindFirstObjectByType<PlayerController>(); var ph = pc ? pc.GetComponent<PlayerHealth>() : null; if (ph) ph.invulnerable = true;
        var es = FindFirstObjectByType<EnemyThreats>(); if (es) es.enabled = false;
        VehicleWheels.AlwaysNear = true;            // the course is far from the player's camera: measure it as the near ones are

        // the course, along +x (the vehicles face +x; their left is +z)
        show = new GameObject("wheel course").transform; show.position = (pc ? pc.transform.position : Vector3.zero) + Vector3.up * 150f;
        asphalt = Rp.Lit("course asphalt", new Color(0.24f, 0.24f, 0.25f), 0f, 0.2f);
        ramp = Rp.Lit("course concrete", new Color(0.55f, 0.52f, 0.47f), 0f, 0.2f);
        Slab("course road", new Vector3(40f, -0.1f, 10f), new Vector3(140f, 0.2f, 50f), Quaternion.identity, asphalt);
        Ramp("ramp up", 10f, 0f, 13f, 0.30f, -3f, 3f);
        Slab("plateau", new Vector3(15f, 0.20f, 0f), new Vector3(4f, 0.2f, 6f), Quaternion.identity, ramp);
        Ramp("ramp down", 17f, 0.30f, 20f, 0f, -3f, 3f);
        Slab("bar under the left", new Vector3(27f, 0.05f, 1.6f), new Vector3(0.45f, 0.10f, 2.4f), Quaternion.identity, ramp);
        Cross("cross slope", 33f, 45f, 0.2f, 3.2f, 0.28f);
        yield return new WaitForSeconds(0.5f);

        var kinds = new[] { "btr", "technical", "technical zu", "saloon" };
        foreach (var k in kinds) yield return Drive(k);

        L($"cost: {VehicleWheels.Ms / System.Math.Max(1, VehicleWheels.Frames):F3} ms a vehicle a frame (over {VehicleWheels.Frames} vehicle-frames)");
        L($"exceptions {exceptions}");
        L($"wheels: failures {fails} - {(fails == 0 && exceptions == 0 ? "PASS" : "FAIL")}");
        log.Flush();
        Application.Quit();
    }

    IEnumerator Drive(string kind)
    {
        var car = new GameObject("probe " + kind); car.transform.SetParent(show, false);
        car.transform.localPosition = new Vector3(-6f, 0, 0); car.transform.localRotation = Quaternion.Euler(0, 90f, 0);
        VehicleWheels vw = null;
        if (kind == "btr") { var b = GunFactory.Btr(car.transform); vw = VehicleWheels.Attach(car, b.root, b.wheels, 0.18f, 26f); }
        else if (kind.StartsWith("technical")) { var m = TechnicalModel.Build(car.transform, kind.EndsWith("zu")); vw = VehicleWheels.Attach(car, m.body, m.wheels, 0.15f, 34f); }
        else
        {
            var body = GunFactory.Saloon(car.transform, GunFactory.SaloonState.Clean, 6, 321);
            if (body) vw = VehicleWheels.Attach(car, body.transform, GunFactory.SaloonWheels(body), 0.12f, 36f);
        }
        if (!vw) { L($"{kind}: no wheels - FAIL"); fails++; Destroy(car); yield break; }
        L($"{kind}: {vw.wheels.Count} wheels, radius {string.Join(" ", vw.wheels.Select(w => (w.r * 100).ToString("F1")))} cm, steering {vw.wheels.Count(w => w.steers)} about z {vw.zRef:F2}; " +
          $"pivots {string.Join(" ", vw.wheels.Select(w => $"({w.restInRoot.x:F2},{w.restInRoot.y:F2},{w.restInRoot.z:F2})"))}");
        yield return null; yield return null;

        var t = car.transform; float worstUp = 0, worstDown = 0; string upAt = "", downAt = "";
        float[] turned = new float[vw.wheels.Count], went = new float[vw.wheels.Count], lastA = vw.wheels.Select(w => w.angle).ToArray();
        string seg = "";
        void Measure()
        {
            for (int i = 0; i < vw.wheels.Count; i++)
            {
                var w = vw.wheels[i];
                float g = vw.Gap(w);
                if (!float.IsNaN(g) && Mathf.Abs(w.spring) < vw.travel - 0.002f)          // at the end of its travel the spring cannot reach: reported apart
                {
                    if (g > worstUp) { worstUp = g; upAt = $"{seg} wheel {i}"; }
                    if (g < worstDown) { worstDown = g; downAt = $"{seg} wheel {i}"; }
                }
                float da = Mathf.DeltaAngle(lastA[i], w.angle); lastA[i] = w.angle;
                turned[i] += da * Mathf.Deg2Rad * w.r;
            }
        }
        // 1. straight on: the ramp, the plateau, the bar under the left, the cross slope
                var shots = new (float x, string file, Vector3 from, Vector3 at)[]
        {
            (11.6f, "ramp_side", new Vector3(0, 0.6f, -9f), new Vector3(0, 0.5f, 0)),
            (12.4f, "ramp_wheel", new Vector3(1.0f, 0.35f, -3.4f), new Vector3(0, 0.4f, -1f)),
            (26.0f, "bar_front", new Vector3(8f, 0.8f, 0.5f), new Vector3(0, 0.5f, 0)),
            (38.5f, "cross_front", new Vector3(9f, 0.9f, 1.0f), new Vector3(0, 0.6f, 0)),
        };
        int si = 0; float vtest = kind == "btr" ? 4.5f : 6f;
        seg = "straight";
        for (float x = -6f; x < 48f; x += vtest * Time.deltaTime)
        {
            Measure(); t.localPosition = new Vector3(x, 0, 0);
            if (si < shots.Length && x >= shots[si].x - (kind == "btr" ? 1.6f : 0.6f))
            {
                var s = shots[si++]; seg = s.file;
                yield return Render($"wheel_{kind}_{s.file}.png", show.TransformPoint(new Vector3(x, 0, 0) + s.from), show.TransformPoint(new Vector3(x, 0, 0) + s.at), 38f);
            }
            yield return null;
        }
        float straightRun = 48f + 6f;
        string rollLine = "";
        for (int i = 0; i < vw.wheels.Count; i++) { float r = turned[i] / straightRun; rollLine += $"{r:F3} "; if (Mathf.Abs(r - 1f) > 0.03f) { fails++; rollLine += "(!) "; } }
        L($"{kind} straight {straightRun:F0} m: tyre roll over distance per wheel {rollLine}");
        // 2. the turn to the left, radius 10 m, at 4 m/s
        seg = "turn"; float R = 10f; var c0 = new Vector3(48f, 0, R); float ang = 0; var steerL = new List<float>(); var steerR = new List<float>(); var frontLog = new List<(float, float)>();
        for (int i = 0; i < turned.Length; i++) turned[i] = 0;
        float turnSpeed = 4f; bool shotT = false;
        while (ang < 90f)
        {
            Measure();
            ang += turnSpeed / R * Mathf.Rad2Deg * Time.deltaTime;
            float ar = ang * Mathf.Deg2Rad;
            t.localPosition = c0 + new Vector3(Mathf.Sin(ar) * R, 0, -Mathf.Cos(ar) * R);
            t.localRotation = Quaternion.Euler(0, 90f - ang, 0);
            if (ang > 35f)
            {
                float zf = vw.wheels.Max(w => w.restInRoot.z), l = 0, r = 0;
                foreach (var w in vw.wheels) if (Mathf.Abs(w.restInRoot.z - zf) < 0.05f) { if (w.restInRoot.x < 0) l = w.steer; else r = w.steer; }
                frontLog.Add((l, r));
            }
            if (!shotT && ang > 45f)
            {
                shotT = true; float zf = vw.wheels.Max(w => w.restInRoot.z), tr = vw.wheels.Max(w => w.restInRoot.x);
                yield return Render($"wheel_{kind}_turn.png", t.TransformPoint(new Vector3(tr + 2.4f, 1.6f, zf + 3.6f)), t.TransformPoint(new Vector3(0, 0.35f, zf)), 42f);
                yield return Render($"wheel_{kind}_turn_top.png", t.TransformPoint(new Vector3(0, 6.5f, zf + 0.5f)), t.TransformPoint(new Vector3(0, 0, zf - 0.3f)), 50f);
            }
            yield return null;
        }
        var front = vw.wheels.Where(w => w.steers).OrderByDescending(w => w.restInRoot.z).First();
        // the front axle alone (the BTR's second axle steers less, by its own Ackermann)
        steerL.Clear(); steerR.Clear();
        foreach (var (l, r) in frontLog) { steerL.Add(l); steerR.Add(r); }
        float L0 = front.restInRoot.z - vw.zRef, track = Mathf.Abs(front.restInRoot.x);
        float inner = Mathf.Atan(L0 / (R - track)) * Mathf.Rad2Deg, outer = Mathf.Atan(L0 / (R + track)) * Mathf.Rad2Deg;
        float sl = steerL.Count > 0 ? steerL.Average() : 0, sr = steerR.Count > 0 ? steerR.Average() : 0;
        bool steerOk = sl < 0 && sr < 0 && Mathf.Abs(-sl - inner) < 2.5f && Mathf.Abs(-sr - outer) < 2.5f && -sl > -sr;
        if (!steerOk) fails++;
        float arc = R * Mathf.PI * 0.5f; string turnRoll = "";
        for (int i = 0; i < vw.wheels.Count; i++)
        {
            var w = vw.wheels[i]; float rr = R + w.restInRoot.x;      // the left wheels on the inside (x < 0); the path's centre is level with the root
            float expect = arc * Mathf.Sqrt(rr * rr + w.restInRoot.z * w.restInRoot.z) / R;
            turnRoll += $"{turned[i] / expect:F2} ";
        }
        L($"{kind} turn left r {R} m: front steer left (inner) {-sl:F1} deg (Ackermann {inner:F1}), right (outer) {-sr:F1} deg (Ackermann {outer:F1}) - {(steerOk ? "PASS" : "FAIL")}; roll over each wheel's own arc {turnRoll}");
        // 3. straight out, then backing up 8 m at 2 m/s
        var dir = t.forward; var start = t.localPosition;
        for (float s = 0; s < 6f; s += 4f * Time.deltaTime) { Measure(); t.localPosition = start + show.InverseTransformDirection(dir) * s; yield return null; }
        for (int i = 0; i < 30; i++) { Measure(); yield return null; }
        for (int i = 0; i < turned.Length; i++) turned[i] = 0;
        seg = "reverse"; start = t.localPosition; bool shotR = false;
        for (float s = 0; s < 8f; s += 2f * Time.deltaTime)
        {
            Measure(); t.localPosition = start - show.InverseTransformDirection(dir) * s;
            if (!shotR && s > 4f) { shotR = true; yield return Render($"wheel_{kind}_reverse.png", t.TransformPoint(new Vector3(-5f, 1.2f, 2f)), t.TransformPoint(new Vector3(0, 0.6f, 0)), 40f); }
            yield return null;
        }
        string back = ""; bool backOk = true;
        for (int i = 0; i < vw.wheels.Count; i++) { float r = turned[i] / -8f; back += $"{r:F2} "; if (Mathf.Abs(r - 1f) > 0.05f) backOk = false; }
        if (!backOk) fails++;
        L($"{kind} backing 8 m: roll over distance (1.00 = backwards at the right speed) {back}- {(backOk ? "PASS" : "FAIL")}");
        bool gapOk = worstUp < 0.015f && worstDown > -0.015f; if (!gapOk) fails++;
        L($"{kind} ground: worst in the air {worstUp * 100:F1} cm ({upAt}), worst into the ground {-worstDown * 100:F1} cm ({downAt}) - {(gapOk ? "PASS" : "FAIL")}");
        Destroy(car);
        yield return null;
    }
}
