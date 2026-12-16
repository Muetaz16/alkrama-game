using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// (16 Dec 2026, the night streets) The city's street lights, for every street of the map (Resources/streets.txt):
//  - the main roads' pole lamps (CityDetail) get their light: a sodium spot under each standing head; the snapped ones have none
//  - every other stretch of street gets wall lamps: a steel arm out of a flat stretch of drawn wall at 3.3-5.2 m, a housing, a glass
//    under it and a spot down onto the street - only where the wall is flat, away from every window, and where nothing at all stands
//    in the lamp's space (no object through another). The walls are tested as drawn: some colliders stand behind the facade, so every
//    drawn mesh gets a collider for the search only, taken off before the scene is saved.
// NightLamps lights them at dusk; only the nearest are real lights. Run again after the city is made anew: it replaces its own lamps.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod NightStreetSetup.Run
public static class NightStreetSetup
{
    const string Root = "Night street lamps", Mats = "Assets/Benghazi/Materials";
    static readonly float[] Heights = { 4.0f, 3.6f, 4.4f, 4.8f, 3.3f, 5.2f };   // over a shop front the wall may be only a lintel or a balcony's band
    const float Spacing = 16f, Clear = 12f, Arm = 0.55f, Reach = 200f;
    const int Mask = ~(1 << 2);

    static Material Mat(string name, Color c, float smooth, float metal, bool emissive)
    {
        var path = $"{Mats}/{name}.mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal); m.enableInstancing = true;
        if (emissive) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; }
        EditorUtility.SetDirty(m); return m;
    }
    static GameObject Part(PrimitiveType p, Transform parent, Vector3 localPos, Vector3 size, Quaternion localRot, Material m, string name)
    {
        var g = GameObject.CreatePrimitive(p); g.name = name; Object.DestroyImmediate(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false); g.transform.localPosition = localPos; g.transform.localRotation = localRot; g.transform.localScale = size;
        var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = m; return g;
    }
    static string Path(Transform t) => t.parent ? Path(t.parent) + "/" + t.name : t.name;
    static readonly Dictionary<string, int> why = new();
    static void Why(string k) => why[k] = why.TryGetValue(k, out var v) ? v + 1 : 1;

    // boxes hashed on a 4 m grid, so a test against thousands of window panes is a look at a few cells
    class Grid
    {
        readonly Dictionary<(int, int), List<Bounds>> cells = new();
        static (int, int) K(float x, float z) => (Mathf.FloorToInt(x / 4f), Mathf.FloorToInt(z / 4f));
        public int Count;
        public void Add(Bounds b) { var a = K(b.min.x, b.min.z); var c = K(b.max.x, b.max.z); for (int x = a.Item1; x <= c.Item1; x++) for (int z = a.Item2; z <= c.Item2; z++) { if (!cells.TryGetValue((x, z), out var l)) cells[(x, z)] = l = new(); l.Add(b); } Count++; }
        public bool Hit(Bounds b) { var a = K(b.min.x, b.min.z); var c = K(b.max.x, b.max.z); for (int x = a.Item1; x <= c.Item1; x++) for (int z = a.Item2; z <= c.Item2; z++) if (cells.TryGetValue((x, z), out var l)) foreach (var q in l) if (q.Intersects(b)) return true; return false; }
    }

    public static void Run()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity");
        foreach (var old in Object.FindObjectsByType<NightLamps>(FindObjectsInactive.Include)) Object.DestroyImmediate(old.gameObject);
        var city = new Bounds(Vector3.zero, new Vector3(Reach * 2 + 60, 400, Reach * 2 + 60));
        var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude).Where(r => r.bounds.Intersects(city)).ToArray();

        // the window panes, one by one (a facade's windows are one mesh), and every small thing
        var windows = new Grid(); var small = new Grid(); var poleGlass = new List<Renderer>(); var heads = new List<Vector3>();
        foreach (var r in renderers)
        {
            var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) continue; var mesh = mf.sharedMesh; var ms = r.sharedMaterials; Vector3[] v = null; var M = r.transform.localToWorldMatrix;
            if (r.bounds.size.magnitude < 8f) small.Add(r.bounds);
            for (int sm = 0; sm < ms.Length && sm < mesh.subMeshCount; sm++)
            {
                if (!ms[sm]) continue; bool win = ms[sm].shader && ms[sm].shader.name.Contains("WindowInterior"), pole = ms[sm].name == "Detail_LampGlass";
                if (!win && !pole) continue; v ??= mesh.vertices; var tr = mesh.GetTriangles(sm);
                for (int k = 0; k < tr.Length; k += 3)
                {
                    var b = new Bounds(M.MultiplyPoint3x4(v[tr[k]]), Vector3.zero); b.Encapsulate(M.MultiplyPoint3x4(v[tr[k + 1]])); b.Encapsulate(M.MultiplyPoint3x4(v[tr[k + 2]]));
                    if (win) windows.Add(b); else heads.Add(b.center);
                }
                if (pole && !poleGlass.Contains(r)) poleGlass.Add(r);
            }
        }
        // the pole lamps' glasses: 12 triangles each, the lamps 28 m apart
        var groups = new List<List<Vector3>>();
        foreach (var c in heads) { var g = groups.FirstOrDefault(q => (q[0] - c).sqrMagnitude < 2.25f); if (g == null) groups.Add(new List<Vector3> { c }); else g.Add(c); }
        var poleAt = groups.Select(g => g.Aggregate(Vector3.zero, (a, h) => a + h) / g.Count).ToList();
        Debug.Log($"[nightstreet] {windows.Count} window triangles, {small.Count} small things, {poleAt.Count} pole lamps in {poleGlass.Count} meshes");

        var temp = new List<MeshCollider>();
        foreach (var r in renderers)
        {
            if (r.GetComponent<Collider>()) continue; var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) continue;
            if (r.sharedMaterials.Any(m => m && (m.renderQueue >= 2450 || m.shader && m.shader.name.Contains("WindowInterior")))) continue;   // decals, glass
            var c = r.gameObject.AddComponent<MeshCollider>(); c.sharedMesh = mf.sharedMesh; temp.Add(c);
        }
        Physics.SyncTransforms(); Debug.Log($"[nightstreet] {temp.Count} drawn meshes given a collider for the search");

        var mArm = Mat("NightLampArm", new Color(0.2f, 0.21f, 0.21f), 0.35f, 0.6f, false); var mHead = AssetDatabase.LoadAssetAtPath<Material>($"{Mats}/Detail_LampHead.mat") ?? mArm;
        var mGlass = Mat("NightLampGlass", new Color(0.82f, 0.8f, 0.74f), 0.85f, 0f, true);
        var root = new GameObject(Root); var lamps = root.AddComponent<NightLamps>();
        var lights = new List<Light>(); var glass = new List<Renderer>(); var power = new List<float>(); var tint = new List<Color>(); var taken = new List<Vector3>();

        Light Spot(Transform parent, Vector3 pos, Quaternion rot, Color col, float intensity, float range, float angle, string name)
        {
            var lg = new GameObject(name); lg.transform.SetParent(parent, false); lg.transform.SetPositionAndRotation(pos, rot);
            var l = lg.AddComponent<Light>(); l.type = LightType.Spot; l.range = range; l.spotAngle = angle; l.innerSpotAngle = angle * 0.45f; l.color = col; l.intensity = intensity;
            l.shadows = LightShadows.None; l.shadowStrength = 0.92f; l.shadowBias = 0.04f; l.shadowNormalBias = 0.4f; l.shadowNearPlane = 0.2f; l.renderMode = LightRenderMode.ForcePixel; l.lightmapBakeType = LightmapBakeType.Realtime; l.enabled = false;
            return l;
        }

        // 1. the poles: a high-pressure sodium lamp; one in five is out (the war)
        var sodium = new Color(1f, 0.64f, 0.33f); var poleRoot = new GameObject("Pole lamps").transform; poleRoot.SetParent(root.transform, false); int dark = 0;
        foreach (var p in poleAt)
        {
            if (Mathf.Abs(p.x) > Reach + 20 || Mathf.Abs(p.z) > Reach + 20) continue;
            float h = Mathf.Abs(Mathf.Sin(p.x * 12.9898f + p.z * 78.233f) * 43758.5453f) % 1f; if (h < 0.2f) { dark++; continue; }
            var l = Spot(poleRoot, p + Vector3.down * 0.04f, Quaternion.Euler(90, 0, 0), sodium, 6f, 20f, 130f, $"Pole light {lights.Count}");
            lights.Add(l); glass.Add(null); power.Add(l.intensity); tint.Add(sodium); taken.Add(p);
        }
        int poleLit = lights.Count;

        // 2. the walls of every street
        var inv = CultureInfo.InvariantCulture; int streets = 0;
        foreach (var line in System.IO.File.ReadAllLines("Assets/Resources/streets.txt"))
        {
            var cs = line.Split('|'); if (cs.Length < 4) continue;
            var pts = cs[3].Split(' ').Where(q => q.Contains(',')).Select(q => { var xy = q.Split(','); return new Vector3(float.Parse(xy[0], inv), 0, float.Parse(xy[1], inv)); }).Where(v => Mathf.Abs(v.x) <= Reach && Mathf.Abs(v.z) <= Reach).ToList();
            if (pts.Count < 2) continue; streets++;
            float width = float.TryParse(cs[1], NumberStyles.Float, inv, out var wv) ? wv : 8f; int side = 1; float since = Spacing * 0.6f;
            for (int k = 0; k + 1 < pts.Count; k++)
            {
                var a = pts[k]; var d = pts[k + 1] - a; float L = d.magnitude; if (L < 0.1f || L > 30f) continue; var along = d / L; var across = new Vector3(-along.z, 0, along.x);
                for (float s = 0; s < L; s += 1f, since += 1f)
                {
                    if (since < Spacing) continue; var c0 = a + along * s;
                    if (!Physics.Raycast(c0 + Vector3.up * 60f, Vector3.down, out var g, 80f, Mask, QueryTriggerInteraction.Ignore)) { Why("no ground"); continue; }
                    if (taken.Any(t => (t - g.point).sqrMagnitude < Clear * Clear)) { Why("lamp near"); continue; }
                    bool placed = false;
                    foreach (int sd in new[] { side, -side })
                    foreach (float hy in Heights)
                    {
                        if (placed) break;
                        var p = g.point + Vector3.up * hy; var dir = across * sd;
                        if (!Physics.Raycast(p, dir, out var hit, width * 0.5f + 7f, Mask, QueryTriggerInteraction.Ignore)) { Why("no wall"); continue; }
                        if (Mathf.Abs(hit.normal.y) > 0.2f || Vector3.Dot(hit.normal, dir) > -0.3f) { Why("not facing the street"); continue; }
                        if (hit.collider.name.StartsWith("Interior") || Path(hit.collider.transform).StartsWith("Interiors/")) { Why("a room"); continue; }   // a room's wall seen through a shop front
                        var n = hit.normal; n.y = 0; n.Normalize(); bool flat = true; var tw = Vector3.Cross(Vector3.up, n);
                        foreach (var o in new[] { new Vector3(0, -0.2f, 0), new Vector3(0, 0.2f, 0), tw * 0.35f, -tw * 0.35f })
                            if (!Physics.Raycast(hit.point + o + n * 0.4f, -n, out var h2, 0.6f, Mask, QueryTriggerInteraction.Ignore) || Vector3.Dot(h2.normal, n) < 0.9f || Mathf.Abs(Vector3.Dot(h2.point - hit.point, n)) > 0.08f) flat = false;
                        if (!flat) { Why("not flat"); continue; }
                        var rot = Quaternion.LookRotation(n, Vector3.up);
                        var box = new Bounds(hit.point + n * 0.01f + Vector3.up * 0.08f, Vector3.zero); box.Encapsulate(hit.point + n * (Arm + 0.3f) + Vector3.down * 0.25f); box.Expand(new Vector3(0.5f, 0, 0.5f));
                        if (windows.Hit(new Bounds(box.center, box.size + Vector3.one * 0.3f))) { Why("window"); continue; }
                        if (Physics.CheckBox(hit.point + n * (0.06f + Arm * 0.5f), new Vector3(0.28f, 0.22f, Arm * 0.5f - 0.02f), rot, Mask, QueryTriggerInteraction.Ignore) || small.Hit(box)) { Why("something there"); continue; }

                        int i = lights.Count - poleLit; bool led = i % 5 == 2;
                        var lamp = new GameObject($"Wall lamp {i}"); lamp.transform.SetParent(root.transform, false); lamp.transform.SetPositionAndRotation(hit.point, rot);
                        Part(PrimitiveType.Cube, lamp.transform, new Vector3(0, 0, 0.012f), new Vector3(0.14f, 0.22f, 0.024f), Quaternion.identity, mArm, "Plate");
                        Part(PrimitiveType.Cylinder, lamp.transform, new Vector3(0, 0.07f, Arm * 0.5f), new Vector3(0.034f, Arm * 0.5f, 0.034f), Quaternion.Euler(90 - 8, 0, 0), mArm, "Arm");
                        Part(PrimitiveType.Cube, lamp.transform, new Vector3(0, 0.0f, Arm + 0.12f), new Vector3(0.2f, 0.09f, 0.36f), Quaternion.Euler(-6, 0, 0), mHead, "Housing");
                        var gl = Part(PrimitiveType.Cube, lamp.transform, new Vector3(0, -0.055f, Arm + 0.13f), new Vector3(0.16f, 0.02f, 0.28f), Quaternion.Euler(-6, 0, 0), mGlass, "Glass");
                        gl.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        var col = led ? new Color(0.86f, 0.93f, 1f) : new Color(1f, 0.74f, 0.47f);
                        var l = Spot(lamp.transform, lamp.transform.TransformPoint(new Vector3(0, -0.09f, Arm + 0.13f)), rot * Quaternion.Euler(90 - 22, 0, 0), col, led ? 3.4f : 4f, 14f, 120f, "Light");
                        lights.Add(l); glass.Add(gl.GetComponent<MeshRenderer>()); power.Add(l.intensity); tint.Add(col); taken.Add(hit.point);
                        side = -sd; since = 0f; placed = true; Why(led ? "placed LED" : "placed warm");
                    }
                }
            }
        }
        foreach (var c in temp) if (c) Object.DestroyImmediate(c);
        lamps.lights = lights.ToArray(); lamps.glass = glass.ToArray(); lamps.power = power.ToArray(); lamps.tint = tint.ToArray(); lamps.poleGlass = poleGlass.ToArray();
        lamps.unsteady = lights.Count > poleLit + 2 ? poleLit + 2 : -1; lamps.centre = Vector3.zero; lamps.radius = 2000f;
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
        Debug.Log("[nightstreet] " + string.Join(", ", why.OrderByDescending(kv => kv.Value).Select(kv => kv.Key + " " + kv.Value)));
        Debug.Log($"[nightstreet] done: {streets} streets, {poleLit} pole lamps lit ({dark} out), {lights.Count - poleLit} wall lamps");
    }
}
