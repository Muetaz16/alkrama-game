using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// BOUNCED LIGHT, THE PILOT STREET (cinematic plan, stage 2, 16 Dec 2026). Adaptive probe volumes with sky occlusion: how much of
// the sky each point sees, and how much comes back off the walls, baked once; the player multiplies it by the sky's light of the
// moment (TimeOfDaySystem.Ambient). One bake for the whole day: no copy per time of day, nothing to blend, nothing to jump.
// One street only, the most shut in of the map, inside one local volume; everywhere else the light is as it was.
//   Unity.exe -batchmode -projectPath ... -executeMethod ProbePilot.Run      (no -quit: the bake runs over many editor frames)
public static class ProbePilot
{
    const string ScenePath = "Assets/Scenes/Corniche.unity";
    const string Set = "Assets/Benghazi/Lighting/ProbePilot.asset", Spots = "Assets/Resources/Lighting/probe_pilot.txt", Name = "Probe volume (pilot street)";
    const float Window = 48f, Eye = 1.65f;

    static float Open(Vector3 p, int n = 96)
    {
        int free = 0;
        for (int i = 0; i < n; i++)
        {
            float u = (i + 0.5f) / n, r = Mathf.Sqrt(u), a = i * 2.39996f;      // cosine-weighted, a golden-angle spiral
            if (!Physics.Raycast(p, new Vector3(r * Mathf.Cos(a), Mathf.Sqrt(1f - u), r * Mathf.Sin(a)), 90f, ~(1 << 2), QueryTriggerInteraction.Ignore)) free++;
        }
        return free / (float)n;
    }
    static bool Ground(Vector3 at, out Vector3 p)
    {
        p = at; if (!Physics.Raycast(at + Vector3.up * 2.2f, Vector3.down, out var h, 6f, ~(1 << 2), QueryTriggerInteraction.Ignore)) return false;
        p = h.point; return h.normal.y > 0.9f;
    }

    public static void Run()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath); Physics.SyncTransforms();
        var inv = CultureInfo.InvariantCulture; float best = 9f; Vector3 A = default, B = default; string street = "";
        var all = new List<(float o, string n)>();
        foreach (var line in File.ReadAllLines("Assets/Resources/streets.txt"))
        {
            var c = line.Split('|'); if (c.Length < 4) continue;
            var pts = new List<Vector3>();
            foreach (var q in c[3].Split(' ')) { var xy = q.Split(','); var v = new Vector3(float.Parse(xy[0], inv), 0f, float.Parse(xy[1], inv)); if (Mathf.Abs(v.x) < 200f && Mathf.Abs(v.z) < 200f && Ground(v, out var g)) pts.Add(g); }
            var open = new float[pts.Count]; for (int i = 0; i < pts.Count; i++) open[i] = Open(pts[i] + Vector3.up * Eye);
            float low = 9f;
            for (int i = 0; i < pts.Count; i++)
            {
                float len = 0f, sum = open[i]; int j = i;
                while (j + 1 < pts.Count && len < Window) { len += Vector3.Distance(pts[j], pts[j + 1]); j++; sum += open[j]; }
                if (len < Window * 0.9f) break;
                float m = sum / (j - i + 1); low = Mathf.Min(low, m);
                if (m < best) { best = m; A = pts[i]; B = pts[j]; street = c[2]; }
            }
            if (low < 9f) all.Add((low, c[2]));
        }
        all.Sort((x, y) => x.o.CompareTo(y.o));
        for (int i = 0; i < Mathf.Min(8, all.Count); i++) Debug.Log($"[probes] open sky {all[i].o:F2} {all[i].n}");
        if (best > 1f) { Debug.LogError("[probes] no street found"); EditorApplication.Exit(1); return; }
        var mid = (A + B) * 0.5f; var dir = (B - A).normalized; var side = Vector3.Cross(Vector3.up, dir);
        Debug.Log($"[probes] pilot: {street} {A:F1} -> {B:F1}, open sky {best:F2}");

        // the test's places: the two ends looking in, a spot under a balcony (a ceiling 2.4 to 6 m up, open to the street) and the open ground beside it
        Vector3 covered = mid, exposed = mid; float gap = -9f;
        for (float t = -Window * 0.5f; t <= Window * 0.5f; t += 0.75f) for (float s = -8f; s <= 8f; s += 0.5f)
        {
            if (!Ground(mid + dir * t + side * s, out var g) || Mathf.Abs(g.y - mid.y) > 0.6f) continue;
            if (!Physics.Raycast(g + Vector3.up * 0.3f, Vector3.up, out var roof, 6f, ~(1 << 2), QueryTriggerInteraction.Ignore) || roof.distance < 2.1f) continue;
            for (int k = -1; k <= 1; k += 2)
            {
                if (!Ground(g + side * (k * 3f), out var o) || Mathf.Abs(o.y - g.y) > 0.3f || Physics.CheckSphere(g + Vector3.up, 0.5f, ~(1 << 2), QueryTriggerInteraction.Ignore) || Physics.CheckSphere(o + Vector3.up, 0.5f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
                if (Physics.Linecast(g + Vector3.up, o + Vector3.up) || Physics.Raycast(o + Vector3.up * 0.3f, Vector3.up, 30f)) continue;
                float q = Open(o + Vector3.up, 64) - Open(g + Vector3.up, 64); if (q > gap) { gap = q; covered = g; exposed = o; }
            }
        }
        Debug.Log($"[probes] under a balcony {covered:F1} open sky {Open(covered + Vector3.up):F2}; beside it {exposed:F1} open sky {Open(exposed + Vector3.up):F2}");
        string V(Vector3 v) => string.Format(inv, "{0:F2},{1:F2},{2:F2}", v.x, v.y, v.z);
        File.WriteAllText(Spots, $"{V(A)}|{V(B)}|{V(covered)}|{V(exposed)}\n", new UTF8Encoding(false)); AssetDatabase.ImportAsset(Spots);

        var old = GameObject.Find(Name); if (old) Object.DestroyImmediate(old);
        var go = new GameObject(Name); go.transform.SetPositionAndRotation(mid + Vector3.up * 9f, Quaternion.LookRotation(dir));
        var pv = go.AddComponent<ProbeVolume>(); pv.mode = ProbeVolume.Mode.Local; pv.size = new Vector3(45f, 24f, Window + 27f); pv.fillEmptySpaces = true;

        Directory.CreateDirectory(Path.GetDirectoryName(Set));
        var set = AssetDatabase.LoadAssetAtPath<ProbeVolumeBakingSet>(Set); bool fresh = !set;
        if (fresh)
        {
            set = ScriptableObject.CreateInstance<ProbeVolumeBakingSet>();
            typeof(ProbeVolumeBakingSet).GetMethod("SetDefaults", BindingFlags.NonPublic | BindingFlags.Instance)?.Invoke(set, null);
            AssetDatabase.CreateAsset(set, Set);
        }
        set.simplificationLevels = 2; set.minDistanceBetweenProbes = 1f; set.minRendererVolumeSize = 0.5f;
        set.skyOcclusion = true; set.skyOcclusionBakingSamples = 2048; set.skyOcclusionBakingBounces = 3; set.skyOcclusionAverageAlbedo = 0.35f; set.skyOcclusionShadingDirection = false;
        string guid = AssetDatabase.AssetPathToGUID(ScenePath); if (fresh) set.TryAddScene(guid);
        EditorUtility.SetDirty(set);
        // the probes caught in a wall take the light of their open neighbours (dilation). Pushing them out of the wall instead (virtual
        // offset) is done inside Unity's lighting baker, which is not run here
        var so = new SerializedObject(set); so.FindProperty("settings.virtualOffsetSettings.useVirtualOffset").boolValue = false;
        so.FindProperty("settings.dilationSettings.enableDilation").boolValue = true; so.FindProperty("settings.dilationSettings.dilationDistance").floatValue = 1.5f;
        so.FindProperty("settings.dilationSettings.dilationIterations").intValue = 2; so.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.SaveAssets();
        // the probe system is made with the pipeline, and the pipeline with the first picture drawn: the PC asset's level, then a few frames of a camera
        quality = QualitySettings.GetQualityLevel(); QualitySettings.SetQualityLevel(QualitySettings.names.Length - 1, true); warm = 0;
        EditorApplication.update += Warm;
    }

    // THE WHOLE CITY (16 Dec 2026, after the pilot street was judged): one volume over every street of the map, as high as its
    // buildings. 1.5 m between probes at the finest (the pilot's 1 m over the city would be ~2.9 million probes, over half a
    // gigabyte), 4.5, 13.5 and 40.5 m where there is nothing near; the probes are streamed to the GPU near the camera.
    // The pilot's test places (probe_pilot.txt) stay as they were.     -executeMethod ProbePilot.City   (no -quit)
    public static void City()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath); Physics.SyncTransforms();
        foreach (var n in new[] { Name, CityName }) { var old = GameObject.Find(n); if (old) Object.DestroyImmediate(old); }
        var inv = CultureInfo.InvariantCulture; var b = new Bounds(); bool any = false;
        foreach (var line in File.ReadAllLines("Assets/Resources/streets.txt"))
        {
            var c = line.Split('|'); if (c.Length < 4) continue;
            foreach (var q in c[3].Split(' ')) { var xy = q.Split(','); if (xy.Length < 2) continue; var v = new Vector3(float.Parse(xy[0], inv), 0f, float.Parse(xy[1], inv)); if (Mathf.Abs(v.x) > 200f || Mathf.Abs(v.z) > 200f) continue; if (!any) { b = new Bounds(v, Vector3.zero); any = true; } else b.Encapsulate(v); }
        }
        b.Expand(new Vector3(30f, 0f, 30f));
        // as high as the buildings in it (the 99th of their tops), so no wall shows the volume's edge
        var tops = new List<float>(); float floor = 0f;
        foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
        {
            var rb = r.bounds; if (rb.size.x > 250f || rb.size.z > 250f || !b.Intersects(rb)) continue; tops.Add(rb.max.y);
        }
        tops.Sort(); float top = Mathf.Min(70f, tops.Count > 0 ? tops[(int)(tops.Count * 0.99f)] + 3f : 40f); floor = -3f;
        var go = new GameObject(CityName); go.transform.position = new Vector3(b.center.x, (floor + top) * 0.5f, b.center.z);
        var pv = go.AddComponent<ProbeVolume>(); pv.mode = ProbeVolume.Mode.Local; pv.size = new Vector3(b.size.x, top - floor, b.size.z); pv.fillEmptySpaces = true;
        Debug.Log($"[probes] city volume {pv.size:F0} at {go.transform.position:F0}, buildings' 99th top {top - 3f:F1} m");
        var set = AssetDatabase.LoadAssetAtPath<ProbeVolumeBakingSet>(Set);
        set.simplificationLevels = 3; set.minDistanceBetweenProbes = 1.5f; set.minRendererVolumeSize = 0.5f; EditorUtility.SetDirty(set); AssetDatabase.SaveAssets();
        quality = QualitySettings.GetQualityLevel(); QualitySettings.SetQualityLevel(QualitySettings.names.Length - 1, true); warm = 0;
        EditorApplication.update += Warm;
    }
    const string CityName = "Probe volume (city)";
    static int quality, warm;
    static void Warm()
    {
        var cg = new GameObject("warm") { hideFlags = HideFlags.HideAndDontSave }; var cam = cg.AddComponent<Camera>(); var rt = RenderTexture.GetTemporary(64, 64, 24); cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; RenderTexture.ReleaseTemporary(rt); Object.DestroyImmediate(cg);
        if (++warm < 5 || (!ProbeReferenceVolume.instance.isInitialized && warm < 60)) return;
        EditorApplication.update -= Warm; var scene = EditorSceneManager.GetActiveScene();
        ProbeReferenceVolume.instance.SetActiveScene(scene);
        Debug.Log($"[probes] system on: {ProbeReferenceVolume.instance.isInitialized}, {SystemInfo.graphicsDeviceName}, compute {SystemInfo.supportsComputeShaders}");
        started = EditorApplication.timeSinceStartup;
        AdaptiveProbeVolumes.SetLightingBakerOverride(new NoBakedLight());
        // a mesh cut down to nothing (the city's "_cut" ones) has no index buffer, and the placing of the probes stops dead at it
        int empty = 0;
        foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude))
        {
            var m = mf.sharedMesh; if (!m) continue; long n = 0; for (int k = 0; k < m.subMeshCount; k++) n += m.GetIndexCount(k); if (n > 0) continue;
            var fl = GameObjectUtility.GetStaticEditorFlags(mf.gameObject); if ((fl & StaticEditorFlags.ContributeGI) != 0) { GameObjectUtility.SetStaticEditorFlags(mf.gameObject, fl & ~StaticEditorFlags.ContributeGI); empty++; }
        }
        Debug.Log($"[probes] {empty} empty meshes left out");
        bool began = false; try { began = AdaptiveProbeVolumes.BakeAsync(); } catch (System.Exception e) { Debug.LogException(e); }
        if (!began) { Debug.LogError("[probes] the bake did not start"); EditorApplication.Exit(1); return; }
        EditorApplication.update += Wait;
    }
    // Every light of the game is live, and with sky occlusion the sky is left out of the lighting bake: what Unity's own lighting
    // baker would give here is nought. (It also takes the whole city with its textures, and the editor dies in it.) So nought it is,
    // and only the probes' validity is worked out: those inside a wall are marked, so that their dark does not leak into the street.
    class NoBakedLight : AdaptiveProbeVolumes.LightingBaker
    {
        NativeArray<SphericalHarmonicsL2> sh; NativeArray<float> bad; NativeArray<Vector4> occ; NativeArray<Vector3> at; ulong done; int inside;
        public override ulong currentStep => done;
        public override ulong stepCount => (ulong)at.Length;
        public override NativeArray<SphericalHarmonicsL2> irradiance => sh;
        public override NativeArray<float> validity => bad;
        public override NativeArray<Vector4> occlusion => occ;
        public override void Initialize(bool withOcclusion, NativeArray<Vector3> p)
        {
            at = p; done = 0; inside = 0; sh = new NativeArray<SphericalHarmonicsL2>(p.Length, Allocator.Persistent); bad = new NativeArray<float>(p.Length, Allocator.Persistent);
            if (withOcclusion) { occ = new NativeArray<Vector4>(p.Length, Allocator.Persistent); for (int i = 0; i < occ.Length; i++) occ[i] = Vector4.one; }
        }
        public override void Initialize(bool withOcclusion, NativeArray<Vector3> p, NativeArray<uint> layers) => Initialize(withOcclusion, p);
        public override bool Step()
        {
            bool was = Physics.queriesHitBackfaces; Physics.queriesHitBackfaces = true;
            for (int k = 0; k < 100000 && done < (ulong)at.Length; k++, done++)
            {
                int i = (int)done; var p = at[i]; float v = 0f;
                if (Physics.CheckSphere(p, 0.02f, ~(1 << 2), QueryTriggerInteraction.Ignore)) v = 1f;
                else for (int d = 0; d < 32; d++)
                {
                    float y = 1f - 2f * (d + 0.5f) / 32f, q = Mathf.Sqrt(1f - y * y), a = d * 2.39996f; var dir = new Vector3(q * Mathf.Cos(a), y, q * Mathf.Sin(a));
                    if (Physics.Raycast(p, dir, out var h, 30f, ~(1 << 2), QueryTriggerInteraction.Ignore) && Vector3.Dot(h.normal, dir) > 0f) v += 1f / 32f;
                }
                bad[i] = v; if (v > 0.25f) inside++;
            }
            Physics.queriesHitBackfaces = was;
            if (done >= (ulong)at.Length) Balance();
            if (done >= (ulong)at.Length) Debug.Log($"[probes] {at.Length} probes, {inside} inside something");
            return true;
        }
        // THE BAKE SET AGAINST THE GAME'S SKY LIGHT. The sky's light of the game already holds what the ground sends back (its "ground"
        // and "horizon" colours), and the bake takes everything below the horizon for a 0.35 grey: a wall in the open came out a third
        // darker than it was set. So the ground's part is given back as far as the place sees the sky: in the open the factor is 1 in
        // every direction, as before the probes. What is still missing is the sun thrown back by the street and the walls across, which
        // a bake for the whole day cannot hold; without it a shaded street at noon was black. It comes in where the place is open, so it
        // goes by a curve, V (1 + Half) / (V + Half): 1 in the open, 0.73 for a street wall that sees a third, 0.38 for a ninth, 0 for none.
        // (A fixed floor of 0.3 was tried: it raised the corners as much as the street, and the street went down a whole stop.)
        // A tenth is left everywhere for the light that has gone round many corners.
        // A probe that sees next to no sky (Shut) is in a closed room or a wall: a metre behind a street wall, it blackened the wall from
        // behind. It is marked bad, and takes the light of the open ones within reach of the dilation; deeper rooms stay dark.
        const float Half = 0.25f, Least = 0.1f, Shut = 0.03f, B0 = 0.28209479f, B1 = 0.48860251f;
        void Balance()
        {
            var f = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public; var t = typeof(AdaptiveProbeVolumes);
            object data = t.GetField("s_BakeData", f).GetValue(null); var job = (AdaptiveProbeVolumes.SkyOcclusionBaker)data.GetType().GetField("skyOcclusionJob", f).GetValue(data);
            var o = job.occlusion; float before = 0f, after = 0f, lo = 9f, hi = 0f; int n = 0, shut = 0;
            for (int i = 0; i < o.Length; i++)
            {
                var v = o[i]; if (v.x * B0 < Shut && bad[i] < 1f) { bad[i] = 1f; shut++; }
                float up = Mathf.Clamp01(v.x * B0 + v.z * B1), side0 = v.x * B0, give = 0.65f * 0.5f * up;
                v.x += give / B0; v.z -= give / B1; float m = Mathf.Max(0f, v.x * B0); v *= (1f - Least) * (1f + Half) / (m + Half); v.x += Least / B0; o[i] = v;
                if (bad[i] < 0.05f && at[i].y > 0.8f && at[i].y < 2.5f) { before += side0; float a = v.x * B0; after += a; lo = Mathf.Min(lo, a); hi = Mathf.Max(hi, a); n++; }
            }
            Debug.Log($"[probes] {shut} shut in; at head height, {n} open probes: a wall's light {before / n:F2} of the open sky's as baked, {after / n:F2} as set (from {lo:F2} to {hi:F2})");
        }
        public override void Dispose() { if (sh.IsCreated) sh.Dispose(); if (bad.IsCreated) bad.Dispose(); if (occ.IsCreated) occ.Dispose(); }
    }
    // Unity takes one small step of the sky's part a turn of the editor (16 of its 2048 rays for 128 thousand probes), and a batch
    // editor with nothing to draw turns a few times a second: the city stood at that for half an hour with the GPU idle. Here the
    // steps are taken one after the other for a third of a second a turn, the GPU waited for now and then so its queue stays short.
    static double said;
    static void Pump(double s)
    {
        var f = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public; var t = typeof(AdaptiveProbeVolumes);
        object data = t.GetField("s_BakeData", f).GetValue(null); if (data == null) return;
        string at = data.GetType().GetField("step", f)?.GetValue(data)?.ToString(); var job = data.GetType().GetField("skyOcclusionJob", f)?.GetValue(data) as AdaptiveProbeVolumes.SkyOcclusionBaker;
        if (at == "SkyOcclusion" && job != null)
        {
            double t0 = EditorApplication.timeSinceStartup; int k = 0;
            while (job.currentStep < job.stepCount && k < 16) { if (!job.Step()) break; k++; }
            AsyncGPUReadback.WaitAllRequests(); if (warmBuf == null) warmBuf = new GraphicsBuffer(GraphicsBuffer.Target.Structured, 1, 4); var one = new uint[1]; warmBuf.GetData(one);
        }
        if (s - said > 20) { said = s; Debug.Log($"[probes] {s:F0} s: {at}, sky {job?.currentStep}/{job?.stepCount}"); }
        EditorApplication.QueuePlayerLoopUpdate();
    }
    static GraphicsBuffer warmBuf;
    static double started;
    static void Wait()
    {
        double s = EditorApplication.timeSinceStartup - started;
        if (AdaptiveProbeVolumes.isRunning) Pump(s);
        if (AdaptiveProbeVolumes.isRunning) { if (s > 5400) { Debug.LogError("[probes] the bake took too long"); AdaptiveProbeVolumes.Cancel(); EditorApplication.update -= Wait; EditorApplication.Exit(1); } return; }
        EditorApplication.update -= Wait; AdaptiveProbeVolumes.SetLightingBakerOverride(null); QualitySettings.SetQualityLevel(quality, false);
        var scene = EditorSceneManager.GetActiveScene(); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
        long size = 0; int n = 0; foreach (var f in Directory.GetFiles(Path.GetDirectoryName(Set), "*.bytes", SearchOption.AllDirectories)) { size += new FileInfo(f).Length; n++; Debug.Log($"[probes] {Path.GetFileName(f)} {new FileInfo(f).Length / 1024f:F0} KB"); }
        Debug.Log($"[probes] baked in {s:F0} s, {n} files, {size / 1048576f:F2} MB"); EditorApplication.Exit(n > 0 ? 0 : 1);
    }
}
