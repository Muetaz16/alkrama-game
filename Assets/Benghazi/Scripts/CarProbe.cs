using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

// Benghazi.exe -carprobe: the city's cars close up, as the owner looks at them. Writes ../unity_shots_urp/carprobe.log
// and carlook_*.png: the saloon in each of its states (clean, shot up, crashed, burnt, on its roof) and one of each of
// the city's other models, set out on a slab of road high over the town in the sun - three-quarter front, the side
// glass against its frame from close in, the rear three-quarter, and under the wrecks from low down.
public class CarProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-carprobe")) return;
        on = true; var go = new GameObject("CarProbe"); DontDestroyOnLoad(go); go.AddComponent<CarProbe>();
    }

    StreamWriter log; string dir; int exceptions;
    void L(string s) { log.WriteLine($"{Time.realtimeSinceStartup:F1}  {s}"); log.Flush(); }
    void OnLog(string msg, string st, LogType t)
    {
        if (t == LogType.Exception) { exceptions++; if (exceptions <= 5) L("EXCEPTION " + msg + " | " + st.Split('\n').FirstOrDefault()); }
        else if (msg.StartsWith("[saloon]") || msg.StartsWith("[cars]")) L(msg);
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

    IEnumerator Start()
    {
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp")); Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(dir, "carlook_*.png")) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "carprobe.log"));
        Application.logMessageReceived += OnLog;
        yield return new WaitForSecondsRealtime(1.5f);
        Loc.Set(Loc.Lang.Arabic);
        GameStart.DeployForTest(HeroRoster.MissionMode.VerticalSlice, 1);
        yield return new WaitForSeconds(3f);
        var pc = FindFirstObjectByType<PlayerController>(); var ph = pc ? pc.GetComponent<PlayerHealth>() : null; if (ph) ph.invulnerable = true;
        L($"saloon badge: {GunFactory.BadgeTris} triangles of the twin grille taken out, a plain grille in their place - {(GunFactory.BadgeTris > 500 ? "PASS" : "FAIL")}");
        L($"city cars: {CityCars.Saloons} saloons, {CityCars.Overturned} on their roofs ({CityCars.Burning} burning), {CityCars.Crashed} crashed, {CityCars.Refitted} refitted");

        // the showroom: a slab of road in the sun, 150 m over the player
        var show = new GameObject("car showroom").transform; show.position = (pc ? pc.transform.position : Vector3.zero) + Vector3.up * 150f;
        var road = GameObject.CreatePrimitive(PrimitiveType.Cube); road.name = "showroom road"; road.transform.SetParent(show, false);
        road.transform.localPosition = new Vector3(20f, -0.05f, 0); road.transform.localScale = new Vector3(90f, 0.1f, 30f);
        road.GetComponent<Renderer>().sharedMaterial = Rp.Lit("showroom asphalt", new Color(0.24f, 0.24f, 0.25f), 0f, 0.2f);

        var states = new[] { GunFactory.SaloonState.Clean, GunFactory.SaloonState.Shot, GunFactory.SaloonState.Crashed, GunFactory.SaloonState.Burnt, GunFactory.SaloonState.Overturned };
        var made = new List<(string name, Transform t)>();
        for (int i = 0; i < states.Length; i++)
        {
            var slot = new GameObject("slot " + states[i]).transform; slot.SetParent(show, false); slot.localPosition = new Vector3(i * 8f, 0, 0);
            var car = GunFactory.Saloon(slot, states[i], 5 + i, states[i] == GunFactory.SaloonState.Burnt ? 2 : 100 + i);
            if (car) made.Add(("saloon_" + states[i].ToString().ToLowerInvariant(), slot));
        }
        // one of each of the city's other models, as the scene has them (their glass, their inside)
        Transform holder = null;
        foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) if (t.name == "Cars" && t.childCount > 0) { holder = t; break; }
        if (holder)
        {
            var seen = new HashSet<string>(); int k = 0;
            foreach (Transform c in holder)
            {
                if (!c.gameObject.activeSelf || c.name.StartsWith("saloon") || c.name == "refitted") continue;
                string model = c.name.Split(' ')[0] + (c.name.Contains("burnt") ? " burnt" : "");
                if (!seen.Add(model) || k >= 6) continue;
                // where it stands in the town (the city's cars are static-batched: a copy would still be drawn back there)
                made.Add(("city_" + model.Replace(' ', '_'), c)); k++;
            }
            L($"city models: {string.Join(", ", seen)}");
        }
        yield return null; yield return null;

        // on its roof: how far the body's shoulders (all of it below the glass) stand off the road - not on stilts
        foreach (var (name, t) in made)
        {
            if (!name.Contains("overturned")) continue;
            var lod = t.GetComponentsInChildren<MeshFilter>(); float gap = 9f, roof = 9f;
            foreach (var mf in lod)
            {
                if (mf.name != "LOD0" || !mf.sharedMesh) continue;
                foreach (var v in mf.sharedMesh.vertices)
                {
                    float wy = mf.transform.TransformPoint(v).y - t.position.y;
                    if (v.y > 0.3f && v.y < 0.86f) gap = Mathf.Min(gap, wy); else if (v.y >= 0.86f) roof = Mathf.Min(roof, wy);
                }
            }
            L($"{name}: shoulders {gap:F2} m off the road (must be under 0.25), roof down to {roof:F2} m - {(gap < 0.25f && roof > -0.12f ? "PASS" : "FAIL")}");
        }

        foreach (var (name, t) in made)
        {
            // the car's own skin only: no smoke, no fire, nothing that reaches far off it
            Bounds b = default; bool any = false;
            foreach (var r in t.GetComponentsInChildren<Renderer>())
                if (r is MeshRenderer && r.bounds.size.magnitude < 9f) { if (!any) b = r.bounds; else b.Encapsulate(r.bounds); any = true; }
            if (!any) b = new Bounds(t.position + Vector3.up * 0.7f, Vector3.one);
            var fwd = t.forward; var right = t.right; var c = b.center; float L0 = Mathf.Max(b.size.z, b.size.x);
            yield return Render($"carlook_{name}_front.png", c + fwd * L0 * 0.95f - right * L0 * 0.75f + Vector3.up * 0.9f, c, 38f);
            yield return Render($"carlook_{name}_rear.png", c - fwd * L0 * 0.95f + right * L0 * 0.75f + Vector3.up * 1.1f, c, 38f);
            // the side glass where it meets the door and the pillars, from 1.6 m
            var glassAt = c + Vector3.up * (b.extents.y * 0.45f) - right * b.extents.x * 0.9f;
            yield return Render($"carlook_{name}_glass.png", glassAt - right * 1.6f + fwd * 0.5f + Vector3.up * 0.15f, glassAt, 42f);
            if (name.Contains("overturned") || name.Contains("burnt") || name.Contains("crashed"))
                yield return Render($"carlook_{name}_low.png", c - right * L0 * 0.8f + fwd * L0 * 0.35f + Vector3.down * (b.extents.y * 0.55f), c + Vector3.up * 0.05f, 44f);
            // on its roof, its underside is what faces the sky: from above and to the side
            if (name.Contains("overturned"))
                yield return Render($"carlook_{name}_under.png", c - right * L0 * 0.55f + fwd * L0 * 0.3f + Vector3.up * 2.6f, c, 44f);
        }
        L($"cars rendered: {made.Count}");
        L($"exceptions: {exceptions}");
        L("done");
        log.Close();
        Application.Quit();
    }
}
