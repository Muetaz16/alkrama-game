// Surface polish: soft normals where the city's generated meshes are faceted by accident.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod SurfacePolish.Run
//
// The generators build every turned or rounded thing (balusters, palm trunks, lamp posts, rubble, domes, pipes)
// out of rings of vertices, and many of them split the vertices along a seam or per face: Unity's
// RecalculateNormals then leaves a hard line down each seam and a lit facet on every flat of a 10-sided turning.
// This pass gives each split vertex the normal of all the faces round its position that lie within 50 degrees of
// its own - an "auto smooth" - so curved surfaces shade round, while the edges that are meant to be sharp (a wall's
// corner, a kerb, a step: 90 degrees) stay sharp. Only normals (and tangents, which follow them) change: no
// vertex moves, nothing is added, the silhouettes, colliders, UVs and the draw calls are as they were.
//
// Conservative by construction: a vertex whose own faces already disagree by more than the angle (one welded
// vertex on a box corner) keeps its normal as it is. Safe to run again (the second run changes nothing).
// Run it after any of the generators (Seafront, CityDetail, Interiors, the city cut) - they write new meshes.
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public static class SurfacePolish
{
    const float SmoothAngle = 50f;          // faces closer than this shade as one surface
    const float Weld = 1e-4f;               // vertices this close (0.1 mm) are the same point
    static readonly string[] Assets =
    {
        "Assets/Benghazi/Detail/Seafront.asset", "Assets/Benghazi/Detail/CityCut.asset",
        "Assets/Benghazi/Detail/CityDetail.asset", "Assets/Benghazi/Detail/Interiors.asset",
    };

    // List the meshes the polish WOULD change, grouped by kind, without saving anything: -executeMethod SurfacePolish.List
    public static void List()
    {
        float cos = Mathf.Cos(SmoothAngle * Mathf.Deg2Rad); var kinds = new SortedDictionary<string, int>();
        foreach (var path in Assets)
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (o is not Mesh m0 || !m0.isReadable || m0.vertexCount == 0) continue;
                var m = Object.Instantiate(m0); int t = Smooth(m, cos); Object.DestroyImmediate(m);
                if (t == 0) continue;
                string k = Kind(m0.name) + (IsRound(m0.name) ? "  [round]" : ""); kinds[k] = kinds.TryGetValue(k, out var c) ? c + 1 : 1;
            }
        foreach (var kv in kinds) Debug.Log($"[polish list] {kv.Key}: {kv.Value}");
    }
    // Only turned and rounded things are softened. Flat-faced architecture (barriers, kerbs, walls, steps, cornices)
    // has real creases at 25-45 degrees that the angle alone cannot tell from a seam - softened, those smear into a
    // rubbery gradient - so they keep the generator's own hard normals.
    static readonly string[] Round = { "Balustrade", "Palm", "Lamp", "Pipe", "Dome", "Pole", "Post", "Column", "Bollard", "Trunk", "Tree", "Bush", "Rock", "Boulder", "Rubble", "Barrel", "Tank", "Tyre", "Tire", "Wheel", "Minaret", "Cable",
        "Dish", "Rebar", "Plastic", "Grass" };     // cylinders and organic litter (their boxes are past the angle anyway)
    static bool IsRound(string name) { foreach (var r in Round) if (name.Contains(r)) return true; return false; }
    static string Kind(string name) => System.Text.RegularExpressions.Regex.Replace(name, @"(_-?\d+)+(_c)?$", "");

    public static void Run()
    {
        float cos = Mathf.Cos(SmoothAngle * Mathf.Deg2Rad);
        int meshes = 0, changed = 0; long verts = 0, turned = 0;
        foreach (var path in Assets)
        {
            int before = changed;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (o is not Mesh m || !m.isReadable || m.vertexCount == 0 || !IsRound(m.name)) continue;
                meshes++; verts += m.vertexCount;
                int t = Smooth(m, cos);
                if (t > 0) { changed++; turned += t; EditorUtility.SetDirty(m); }
            }
            Debug.Log($"[polish] {path}: {changed - before} meshes softened");
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[polish] {meshes} meshes, {verts} vertices looked at; {changed} meshes changed, {turned} vertex normals turned more than 3 deg");
    }

    // The close-up audit:  -executeMethod SurfacePolish.Audit
    // Each kind of polished mesh alone under a low warm side light, rendered twice from the same camera: with the
    // generator's own normals (RecalculateNormals - how they came out of Seafront/CityDetail) and with the polished
    // ones, side by side in D:/Alkarama/polish_audit. Rubbery or warped shading on a sharp edge shows up there.
    public static void Audit()
    {
        const string outDir = "D:/Alkarama/polish_audit"; System.IO.Directory.CreateDirectory(outDir);
        UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.42f, 0.36f, 0.4f); RenderSettings.ambientEquatorColor = new Color(0.36f, 0.3f, 0.27f); RenderSettings.ambientGroundColor = new Color(0.2f, 0.16f, 0.13f);
        var sun = new GameObject("sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.color = new Color(1f, 0.72f, 0.48f); sun.intensity = 1.6f; sun.shadows = LightShadows.Soft;
        var cam = new GameObject("cam").AddComponent<Camera>(); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.33f, 0.36f, 0.42f); cam.fieldOfView = 40f; cam.nearClipPlane = 0.02f;
        var rt = new RenderTexture(900, 700, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 }; cam.targetTexture = rt;
        var go = new GameObject("subject"); var mf = go.AddComponent<MeshFilter>(); var mr = go.AddComponent<MeshRenderer>();
        var picks = new List<Mesh>();
        foreach (var (path, want, count) in new[] { ("Assets/Benghazi/Detail/Seafront.asset", "Balustrade", 2), ("Assets/Benghazi/Detail/Seafront.asset", "", 2), ("Assets/Benghazi/Detail/CityCut.asset", "", 2), ("Assets/Benghazi/Detail/CityDetail.asset", "", 4), ("Assets/Benghazi/Detail/Interiors.asset", "", 1) })
        {
            int got = 0;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (got >= count) break;
                if (o is not Mesh m || !m.isReadable || picks.Contains(m) || (want != "" && !m.name.Contains(want))) continue;
                if (want == "" && m.name.Contains("Balustrade")) continue;
                // only the meshes the polish changed: ones whose own RecalculateNormals differ from what is stored
                var c = Object.Instantiate(m); c.RecalculateNormals(); var a2 = c.normals; var b2 = m.normals; int diff = b2.Length == a2.Length ? 0 : -1000000;
                for (int i = 0; diff >= 0 && i < a2.Length; i++) if (Vector3.Dot(a2[i], b2[i]) < 0.9986f) diff++;
                Object.DestroyImmediate(c);
                if (diff < 20) continue;
                picks.Add(m); got++;
            }
        }
        var shot = new Texture2D(900, 700, TextureFormat.RGB24, false); int idx = 0;
        foreach (var m in picks)
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); mat.SetColor("_BaseColor", new Color(0.82f, 0.8f, 0.76f)); mat.SetFloat("_Smoothness", 0.35f);
            var arr = new Material[m.subMeshCount]; for (int i = 0; i < arr.Length; i++) arr[i] = mat; mr.sharedMaterials = arr;
            var v = m.vertices; var b = m.bounds;
            var focus = v[v.Length / 2];                                            // a close look at one piece of it
            var original = Object.Instantiate(m); original.RecalculateNormals(); original.RecalculateTangents();
            var both = new Texture2D(1800, 700, TextureFormat.RGB24, false);
            for (int pass = 0; pass < 2; pass++)
            {
                mf.sharedMesh = pass == 0 ? original : m;
                var dir = new Vector3(0.8f, 0.35f, -0.6f).normalized; float dist = Mathf.Clamp(b.size.magnitude * 0.05f, 1.2f, 3.5f);
                cam.transform.position = focus + dir * dist; cam.transform.LookAt(focus);
                sun.transform.rotation = Quaternion.LookRotation(new Vector3(-0.9f, -0.12f, 0.35f));      // the sun 7 degrees up, raking
                cam.Render(); RenderTexture.active = rt; shot.ReadPixels(new Rect(0, 0, 900, 700), 0, 0); shot.Apply();
                both.SetPixels(pass * 900, 0, 900, 700, shot.GetPixels());
            }
            RenderTexture.active = null; both.Apply();
            System.IO.File.WriteAllBytes($"{outDir}/{idx++:D2}_{m.name}.png", both.EncodeToPNG());
            Object.DestroyImmediate(original);
        }
        Debug.Log($"[polish audit] {picks.Count} meshes rendered before | after to {outDir}");
    }

    // returns how many vertex normals it turned by more than 3 degrees
    static int Smooth(Mesh m, float cos)
    {
        var v = m.vertices; var n = m.normals; if (n == null || n.Length != v.Length) return 0;
        // face normals (area-weighted: the length of the cross product), and which faces touch each vertex
        var faceN = new List<Vector3>(); var ownFaces = new List<int>[v.Length];
        var atPoint = new Dictionary<(long, long, long), List<int>>();          // faces round each welded position
        var key = new (long, long, long)[v.Length];
        for (int i = 0; i < v.Length; i++) key[i] = (Mathf.RoundToInt(v[i].x / Weld), Mathf.RoundToInt(v[i].y / Weld), Mathf.RoundToInt(v[i].z / Weld));
        for (int s = 0; s < m.subMeshCount; s++)
        {
            if (m.GetTopology(s) != MeshTopology.Triangles) continue;
            var tri = m.GetTriangles(s);
            for (int k = 0; k + 2 < tri.Length; k += 3)
            {
                int a = tri[k], b = tri[k + 1], c = tri[k + 2];
                var fn = Vector3.Cross(v[b] - v[a], v[c] - v[a]); if (fn.sqrMagnitude < 1e-16f) continue;
                int f = faceN.Count; faceN.Add(fn);
                foreach (int x in new[] { a, b, c })
                {
                    (ownFaces[x] ??= new List<int>(6)).Add(f);
                    if (!atPoint.TryGetValue(key[x], out var l)) atPoint[key[x]] = l = new List<int>(8);
                    if (l.Count == 0 || l[l.Count - 1] != f) l.Add(f);
                }
            }
        }
        int turned = 0; var outN = (Vector3[])n.Clone();
        for (int i = 0; i < v.Length; i++)
        {
            var own = ownFaces[i]; if (own == null) continue;
            // the direction of the vertex's own surface; if its own faces already part (a welded box corner), leave it
            Vector3 me = Vector3.zero; foreach (int f in own) me += faceN[f]; if (me.sqrMagnitude < 1e-20f) continue; me.Normalize();
            bool split = false; foreach (int f in own) if (Vector3.Dot(faceN[f].normalized, me) < cos) { split = true; break; }
            if (split) continue;
            Vector3 sum = Vector3.zero;
            foreach (int f in atPoint[key[i]]) if (Vector3.Dot(faceN[f].normalized, me) >= cos) sum += faceN[f];
            if (sum.sqrMagnitude < 1e-20f) continue;
            sum.Normalize();
            if (Vector3.Dot(sum, n[i]) < 0.9986f) turned++;                     // more than 3 degrees
            outN[i] = sum;
        }
        if (turned == 0) return 0;
        m.normals = outN;
        if (m.tangents != null && m.tangents.Length == v.Length && m.uv != null && m.uv.Length == v.Length) m.RecalculateTangents();
        return turned;
    }
}
