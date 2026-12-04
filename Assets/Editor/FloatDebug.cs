// Rays across the view of a cleared lot: what is the thing floating there? (log only)
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod FloatDebug.Run -- x z ax az
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
public static class FloatDebug
{
    static string PathOf(Transform t) { var s = t.name; while (t.parent) { t = t.parent; s = t.name + "/" + s; } return s; }
    public static void Run()
    {
        var a = System.Environment.GetCommandLineArgs(); int i = System.Array.IndexOf(a, "--");
        float x = float.Parse(a[i + 1]), z = float.Parse(a[i + 2]), ax = float.Parse(a[i + 3]), az = float.Parse(a[i + 4]);
        EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity"); Physics.SyncTransforms();
        var away = new Vector3(ax, 0, az); var eye = new Vector3(x, 1.7f, z) - away * 25f; var at = new Vector3(x, 6f, z);
        var rot = Quaternion.LookRotation(at - eye);
        var seen = new System.Collections.Generic.Dictionary<string, int>();
        for (int u = -30; u <= 30; u += 2) for (int v = 0; v <= 30; v += 2)
        {
            var d = rot * Quaternion.Euler(-v, u, 0) * Vector3.forward;
            if (!Physics.Raycast(eye, d, out var h, 120f)) continue;
            if (h.point.y < 3.5f) continue;
            var r = h.collider.GetComponent<Renderer>();
            var k = PathOf(h.collider.transform) + " | " + (r && r.sharedMaterial ? r.sharedMaterial.name : "-") + $" | hit y {h.point.y:F0}";
            k = k.Substring(0, System.Math.Min(160, k.Length));
            seen[k] = seen.TryGetValue(k, out var c) ? c + 1 : 1;
        }
        foreach (var kv in seen.OrderByDescending(k => k.Value)) Debug.Log($"[float] {kv.Value,3} {kv.Key}");
        // and everything with a renderer whose bounds sit in the air over the lot
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            var b = r.bounds; if (b.size.magnitude > 40f || b.min.y < 3f) continue;
            if (new Vector2(b.center.x - x, b.center.z - z).magnitude > 20f) continue;
            Debug.Log($"[float-air] {PathOf(r.transform)} {(r.sharedMaterial ? r.sharedMaterial.name : "")} bounds {b.center} {b.size}");
        }
    }

    // Every scanned boulder and every piece still wearing a rock / rubble material: where it is, how high its
    // bottom is and how far down the first thing under it lies (its own colliders skipped).
    public static void Boulders()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity"); Physics.SyncTransforms();
        int n = 0, air = 0;
        foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            if (!r.enabled || !r.sharedMaterial) continue;
            string mn = r.sharedMaterial.name;
            if (!(mn == "Boulder" || mn == "Rock" || mn.Contains("Rubble") || mn == "RuinStone" || mn.Contains("Detail_RubbleChunk"))) continue;
            var b = r.bounds; n++;
            var root = r.transform.parent && r.transform.parent.name.StartsWith("LOD") ? r.transform.parent : r.transform;
            if (r.transform.parent && r.transform.parent.name == "Boulder") root = r.transform.parent;
            float gap = 99f;
            foreach (var h in Physics.RaycastAll(new Vector3(b.center.x, b.min.y + 0.3f, b.center.z), Vector3.down, 30f))
            { if (h.collider.transform.IsChildOf(root)) continue; gap = Mathf.Min(gap, h.distance - 0.3f); }
            if (gap > 0.5f || b.min.y > 1.8f) { air++; Debug.Log($"[boulder] {PathOf(r.transform)} mat={mn} center={b.center} size={b.size} minY={b.min.y:F2} gapBelow={gap:F2}"); }
        }
        Debug.Log($"[boulder] {n} rock/rubble renderers, {air} high or unsupported");
        // what each breakwater boulder stands on: the first thing a ray from high above meets beside the boulder
        var bw = GameObject.Find("Breakwater"); if (!bw) return;
        var tally = new System.Collections.Generic.Dictionary<string, int>();
        foreach (Transform t in bw.transform)
        {
            var rs = t.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) continue;
            var b = rs[0].bounds; foreach (var q in rs) b.Encapsulate(q.bounds);
            string under = "nothing"; float hy = -99;
            var hits = Physics.RaycastAll(new Vector3(b.center.x, 60f, b.center.z), Vector3.down, 120f);
            System.Array.Sort(hits, (p, q) => p.distance.CompareTo(q.distance));
            foreach (var hh in hits)
            {
                if (hh.collider.transform.IsChildOf(t)) continue;
                var rr = hh.collider.GetComponent<Renderer>();
                under = PathOf(hh.collider.transform).Split('/')[0] + ":" + (rr && rr.sharedMaterial ? rr.sharedMaterial.name : hh.collider.name); hy = hh.point.y; break;
            }
            string kind = b.min.y > 1.8f ? "HIGH" : "low";
            tally[kind + " on " + under] = tally.TryGetValue(kind + " on " + under, out var c0) ? c0 + 1 : 1;
            if (b.min.y > 1.8f || !under.Contains("Sand")) Debug.Log($"[boulder-on] {t.GetSiblingIndex()} {b.center} minY={b.min.y:F1} size={b.size.x:F1} on {under} at y={hy:F1}");
        }
        foreach (var kv in tally.OrderByDescending(k => k.Value)) Debug.Log($"[boulder-tally] {kv.Value,4} {kv.Key}");
    }

    // Everything drawn high up with nothing under it and nothing beside it to hang from: a thing in the sky.
    //   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod FloatDebug.SkyAudit
    public static void SkyAudit()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity"); Physics.SyncTransforms();
        int n = 0, odd = 0;
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (!r.enabled || r is ParticleSystemRenderer) continue;
            var b = r.bounds; if (b.min.y < 3.5f || b.size.magnitude > 80f) continue;
            n++;
            var self = r.transform;
            bool Mine(Collider c) => c.transform == self || c.transform.IsChildOf(self);
            // something under it (within 1.2 m) at its middle or any corner?
            bool under = false;
            foreach (var o in new[] { Vector2.zero, new Vector2(-0.4f, -0.4f), new Vector2(0.4f, -0.4f), new Vector2(-0.4f, 0.4f), new Vector2(0.4f, 0.4f) })
            {
                var p = new Vector3(b.center.x + o.x * b.size.x, b.min.y + 0.05f, b.center.z + o.y * b.size.z);
                foreach (var h in Physics.RaycastAll(p, Vector3.down, 1.25f)) if (!Mine(h.collider)) { under = true; break; }
                if (under) break;
            }
            if (under) continue;
            // touching anything beside it (a wall it is fixed to)?
            bool beside = false;
            foreach (var c in Physics.OverlapBox(b.center, b.extents + Vector3.one * 0.3f)) if (!Mine(c)) { beside = true; break; }
            if (beside) continue;
            odd++;
            var mf = r.GetComponent<MeshFilter>();
            Debug.Log($"[sky] {PathOf(r.transform)} | mat={(r.sharedMaterial ? r.sharedMaterial.name : "-")} | mesh={(mf && mf.sharedMesh ? mf.sharedMesh.name : "-")} | min y {b.min.y:F1} size {b.size} centre {b.center}");
        }
        Debug.Log($"[sky] {n} renderers above 3.5 m, {odd} with nothing under or beside them");
    }

    // A picture of a spot: -- ex ey ez tx ty tz file
    public static void Shoot()
    {
        var a = System.Environment.GetCommandLineArgs(); int i = System.Array.IndexOf(a, "--");
        var f = new float[6]; for (int k = 0; k < 6; k++) f[k] = float.Parse(a[i + 1 + k], System.Globalization.CultureInfo.InvariantCulture);
        EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity");
        var go = new GameObject("shot cam"); var cam = go.AddComponent<Camera>(); cam.fieldOfView = 50; cam.nearClipPlane = 0.1f; cam.farClipPlane = 2000;
        go.transform.position = new Vector3(f[0], f[1], f[2]); go.transform.LookAt(new Vector3(f[3], f[4], f[5]));
        var rt = new RenderTexture(1280, 720, 24); cam.targetTexture = rt; cam.Render();
        RenderTexture.active = rt; var t = new Texture2D(1280, 720, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); t.Apply();
        System.IO.File.WriteAllBytes(a[i + 7], t.EncodeToPNG());
        // and what the Node-22 pieces are
        foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            if (!r.transform.parent || r.transform.parent.name != "Node-22") continue;
            var b = r.bounds; var mf = r.GetComponent<MeshFilter>();
            bool under = Physics.Raycast(new Vector3(b.center.x, b.min.y + 0.05f, b.center.z), Vector3.down, out var h, 60f);
            Debug.Log($"[n22] {r.name} mats={string.Join(",", System.Array.ConvertAll(r.sharedMaterials, m => m ? m.name : "null"))} tris={(mf && mf.sharedMesh ? mf.sharedMesh.triangles.Length / 3 : 0)} min y {b.min.y:F1} size {b.size} centre {b.center} gap {(under ? h.distance : -1):F1} on {(under ? PathOf(h.collider.transform) : "-")}");
        }
    }

    // What stands over the four smoke columns (CityDetail.War: the tops of burning buildings)
    public static void OverSmoke()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity");
        var atm = Object.FindFirstObjectByType<Atmosphere>();
        if (!atm) { Debug.Log("[oversmoke] no Atmosphere"); return; }
        foreach (var s in atm.smoke)
        {
            Debug.Log($"[oversmoke] column at {s}");
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled) continue;
                var b = r.bounds; if (b.size.magnitude > 60f) continue;
                if (b.max.y < s.y - 1.5f) continue;
                if (new Vector2(b.center.x - s.x, b.center.z - s.z).magnitude > 14f) continue;
                var mf = r.GetComponent<MeshFilter>();
                Debug.Log($"[oversmoke]   {PathOf(r.transform)} | {r.GetType().Name} | mats={string.Join(",", System.Array.ConvertAll(r.sharedMaterials, m => m ? m.name : "null"))} | mesh={(mf && mf.sharedMesh ? mf.sharedMesh.name + " v" + mf.sharedMesh.vertexCount : "-")} | y {b.min.y:F1}-{b.max.y:F1} size {b.size} centre {b.center}");
            }
        }
    }

    // What stands in or beyond the boundary smoke (|x| or |z| past 220 m), and how high: vertex by vertex, so merged
    // meshes count too. Also every vertex above 24 m anywhere (the tallest buildings are lower).
    public static void PastEdge()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity");
        foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
        {
            var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh || !mf.sharedMesh.isReadable) continue;
            var v = mf.sharedMesh.vertices; var m = r.transform.localToWorldMatrix;
            int past = 0, high = 0; float top = -999, edge = 0; Vector3 pp = Vector3.zero, hp = Vector3.zero;
            foreach (var lv in v)
            {
                var w = m.MultiplyPoint3x4(lv); float e = Mathf.Max(Mathf.Abs(w.x), Mathf.Abs(w.z));
                if (e > 220f && w.y > 4f) { past++; if (w.y > top) { top = w.y; pp = w; } edge = Mathf.Max(edge, e); }
                if (w.y > 24f) { high++; hp = w; }
            }
            if (past > 0 || high > 0)
                Debug.Log($"[edge] {PathOf(r.transform)} | mats={string.Join(",", System.Array.ConvertAll(r.sharedMaterials, x => x ? x.name : "null"))} | mesh={mf.sharedMesh.name} v{v.Length} | past edge {past} (top {top:F1} at {pp}, out to {edge:F0}) | above 24 m {high} (e.g. {hp})");
        }
        Debug.Log("[edge] done");
        foreach (var name in new[] { "Node-24" })
        {
            var root = GameObject.Find("Benghazi Corniche/" + name); if (!root) { Debug.Log($"[pick] {name} missing"); continue; }
            foreach (var r in root.GetComponentsInChildren<Renderer>())
            {
                var c0 = r.bounds.center; if (new Vector2(c0.x - 14f, c0.z + 185f).magnitude > 12f) continue;
                var b = r.bounds; var mf = r.GetComponent<MeshFilter>();
                bool hit = Physics.Raycast(new Vector3(b.center.x, b.min.y - 0.05f, b.center.z), Vector3.down, out var h, 200f);
                Debug.Log($"[pick] {PathOf(r.transform)} enabled {r.enabled} mat={(r.sharedMaterial ? r.sharedMaterial.name + "/" + r.sharedMaterial.shader.name : "null")} tris {(mf && mf.sharedMesh ? mf.sharedMesh.triangles.Length / 3 : 0)} y {b.min.y:F1}-{b.max.y:F1} size {b.size} centre {b.center} | below: {(hit ? PathOf(h.collider.transform) + " gap " + h.distance.ToString("F1") : "nothing")}");
            }
        }
    }

    // Which mesh is under a pixel of a Shoot picture: -- ex ey ez tx ty tz px py [px py ...] (1280x720, y from top).
    // Triangle by triangle, so things with no collider are found too.
    public static void Pick()
    {
        var a = System.Environment.GetCommandLineArgs(); int i = System.Array.IndexOf(a, "--");
        var f = new float[a.Length - i - 1]; for (int k = 0; k < f.Length; k++) f[k] = float.Parse(a[i + 1 + k], System.Globalization.CultureInfo.InvariantCulture);
        EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity");
        var go = new GameObject("pick cam"); var cam = go.AddComponent<Camera>(); cam.fieldOfView = 50; cam.nearClipPlane = 0.1f; cam.farClipPlane = 2000; cam.aspect = 1280f / 720f;
        cam.targetTexture = new RenderTexture(1280, 720, 24); cam.aspect = 1280f / 720f;
        go.transform.position = new Vector3(f[0], f[1], f[2]); go.transform.LookAt(new Vector3(f[3], f[4], f[5]));
        var rs = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
        for (int p = 6; p + 1 < f.Length; p += 2)
        {
            var ray = cam.ViewportPointToRay(new Vector3(f[p] / 1280f, 1f - f[p + 1] / 720f, 0));
            float best = 1e9f; MeshRenderer hit = null; Vector3 triA = default, triB = default, triC = default;
            foreach (var r in rs)
            {
                if (!r.enabled) continue;
                if (!r.bounds.IntersectRay(ray, out var bd) || bd > best) continue;
                var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) continue; if (!mf.sharedMesh.isReadable) { Debug.Log($"[pick]   unreadable {PathOf(r.transform)} entry {bd:F1}"); continue; }
                var v = mf.sharedMesh.vertices; var t = mf.sharedMesh.triangles; var m = r.transform.localToWorldMatrix;
                for (int q = 0; q < t.Length; q += 3)
                {
                    Vector3 A = m.MultiplyPoint3x4(v[t[q]]), B = m.MultiplyPoint3x4(v[t[q + 1]]), C = m.MultiplyPoint3x4(v[t[q + 2]]);
                    var e1 = B - A; var e2 = C - A; var pv = Vector3.Cross(ray.direction, e2); float det = Vector3.Dot(e1, pv);
                    if (Mathf.Abs(det) < 1e-9f) continue; float inv = 1f / det; var tv = ray.origin - A;
                    float u = Vector3.Dot(tv, pv) * inv; if (u < 0 || u > 1) continue;
                    var qv = Vector3.Cross(tv, e1); float w = Vector3.Dot(ray.direction, qv) * inv; if (w < 0 || u + w > 1) continue;
                    float d = Vector3.Dot(e2, qv) * inv; if (d > 0.1f && d < best) { best = d; hit = r; triA = A; triB = B; triC = C; }
                }
            }
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!r.enabled || !r.bounds.IntersectRay(ray, out var bd) || bd > 2000f) continue;
                var mfc = r.GetComponent<MeshFilter>();
                if (r is MeshRenderer && mfc && mfc.sharedMesh && mfc.sharedMesh.isReadable && r.bounds.size.magnitude < 120f) continue;
                Debug.Log($"[pick]   candidate (no triangles read) {PathOf(r.transform)} {r.GetType().Name} mat={(r.sharedMaterial ? r.sharedMaterial.name : "-")} entry {bd:F1} bounds {r.bounds.center} {r.bounds.size}");
            }
            var mf2 = hit ? hit.GetComponent<MeshFilter>() : null;
            Debug.Log(hit ? $"[pick] pixel ({f[p]},{f[p + 1]}): {PathOf(hit.transform)} mat={(hit.sharedMaterial ? hit.sharedMaterial.name : "-")} mesh={(mf2 && mf2.sharedMesh ? mf2.sharedMesh.name : "-")} at {ray.GetPoint(best)} dist {best:F1} tri {triA:F2} {triB:F2} {triC:F2}" : $"[pick] pixel ({f[p]},{f[p + 1]}): sky");
        }
    }

    // The nearest triangle along given rays (from the sky probe's "[sky] ray" lines): -- ox oy oz dx dy dz [...]
    public static void PickRay()
    {
        var a = System.Environment.GetCommandLineArgs(); int i = System.Array.IndexOf(a, "--");
        var f = new float[a.Length - i - 1]; for (int k = 0; k < f.Length; k++) f[k] = float.Parse(a[i + 1 + k], System.Globalization.CultureInfo.InvariantCulture);
        EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity");
        var rs = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
        for (int p = 0; p + 5 < f.Length; p += 6)
        {
            var ray = new Ray(new Vector3(f[p], f[p + 1], f[p + 2]), new Vector3(f[p + 3], f[p + 4], f[p + 5]));
            var hits = new System.Collections.Generic.List<(float, string)>();
            foreach (var r in rs)
            {
                if (!r.enabled || !r.bounds.IntersectRay(ray, out var bd) || bd > 400f) continue;
                var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh || !mf.sharedMesh.isReadable) continue;
                var v = mf.sharedMesh.vertices; var m = r.transform.localToWorldMatrix; var mesh = mf.sharedMesh;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var t = mesh.GetTriangles(s);
                    for (int q = 0; q < t.Length; q += 3)
                    {
                        Vector3 A = m.MultiplyPoint3x4(v[t[q]]), B = m.MultiplyPoint3x4(v[t[q + 1]]), C = m.MultiplyPoint3x4(v[t[q + 2]]);
                        var e1 = B - A; var e2 = C - A; var pv = Vector3.Cross(ray.direction, e2); float det = Vector3.Dot(e1, pv);
                        if (Mathf.Abs(det) < 1e-9f) continue; float inv = 1f / det; var tv = ray.origin - A;
                        float u = Vector3.Dot(tv, pv) * inv; if (u < 0 || u > 1) continue;
                        var qv = Vector3.Cross(tv, e1); float w = Vector3.Dot(ray.direction, qv) * inv; if (w < 0 || u + w > 1) continue;
                        float d = Vector3.Dot(e2, qv) * inv; if (d < 0.3f || d > 400f) continue;
                        var mat = r.sharedMaterials.Length > s && r.sharedMaterials[s] ? r.sharedMaterials[s].name : "-";
                        hits.Add((d, $"{PathOf(r.transform)} mesh={mesh.name} sub {s} mat={mat} tri {A:F2} {B:F2} {C:F2}"));
                    }
                }
            }
            hits.Sort((x, y) => x.Item1.CompareTo(y.Item1));
            Debug.Log($"[ray] {ray.origin:F2} -> {ray.direction:F3}: {hits.Count} hits");
            foreach (var h in hits.Take(4)) Debug.Log($"[ray]   {h.Item1:F1} m: {h.Item2}");
        }
    }

    // What MapBoundary.HideBeyond hides: renderers wholly past 290 m on x or z, counted by top-level group and name
    public static void Beyond()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity");
        var count = new System.Collections.Generic.Dictionary<string, int>(); var ex = new System.Collections.Generic.Dictionary<string, string>();
        foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (r is ParticleSystemRenderer) continue;
            var b = r.bounds; float lim = 290f;
            if (!(b.min.x > lim || b.max.x < -lim || b.min.z > lim || b.max.z < -lim)) continue;
            var t = r.transform; var top = t; while (top.parent && top.parent.parent) top = top.parent;
            string key = (t.root.name + "/" + (top == t.root ? "" : top.name)) + " :: " + System.Text.RegularExpressions.Regex.Replace(r.name, @"[\d_\-\(\) ]+$", "");
            count[key] = count.TryGetValue(key, out int c) ? c + 1 : 1; ex[key] = $"{b.center:F0} size {b.size:F0} max y {b.max.y:F1}";
        }
        foreach (var kv in count.OrderByDescending(k => k.Value)) Debug.Log($"[beyond] {kv.Value} x {kv.Key} | e.g. {ex[kv.Key]}");
    }

    public static void AuditScene()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity");
        Physics.SyncTransforms();
        var player = GameObject.Find("Player");
        var ppos = player ? player.transform.position : Vector3.zero;
        Debug.Log($"[audit] player at {ppos}");

        // 1. Find floating rocks / boulders / rubble / chunks / any non-building mesh hovering high above ground
        int floatCount = 0;
        foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
        {
            var r = mf.GetComponent<MeshRenderer>();
            if (!r || !r.enabled || !mf.sharedMesh) continue;
            var b = r.bounds;
            string nm = PathOf(mf.transform);
            string mn = r.sharedMaterial ? r.sharedMaterial.name : "-";
            // Check single-object floaters (small/medium bounds whose bottom is > 4m in the air with empty space beneath)
            if (b.min.y > 3.5f && b.size.x < 35f && b.size.z < 35f && b.size.y < 25f && !nm.Contains("Palm") && !nm.Contains("Lamp") && !nm.Contains("Wire"))
            {
                bool supported = Physics.Raycast(new Vector3(b.center.x, b.min.y + 0.1f, b.center.z), Vector3.down, out var dh, 1.5f);
                if (!supported)
                {
                    Debug.Log($"[audit-float] {nm} | mat={mn} | minY={b.min.y:F1} maxY={b.max.y:F1} size={b.size} center={b.center} tris={mf.sharedMesh.triangles.Length / 3}");
                    floatCount++;
                }
            }
            // Also inspect merged rubble/rock/heap meshes for individual triangles floating > 5m in the air!
            if (mn.Contains("Rubble") || mn.Contains("Rock") || mn.Contains("Boulder") || nm.Contains("Rubble") || nm.Contains("Rock") || nm.Contains("Heap"))
            {
                var M = mf.transform.localToWorldMatrix;
                var verts = mf.sharedMesh.vertices;
                float maxY = float.MinValue; Vector3 highPt = Vector3.zero; int highVerts = 0;
                for (int k = 0; k < verts.Length; k++)
                {
                    var w = M.MultiplyPoint3x4(verts[k]);
                    if (w.y > 5.0f) { highVerts++; if (w.y > maxY) { maxY = w.y; highPt = w; } }
                }
                if (highVerts > 0)
                    Debug.Log($"[audit-highrock] {nm} | mat={mn} | highVerts={highVerts}/{verts.Length} maxY={maxY:F1} at={highPt}");
            }
            // Check Interiors / Cut pieces / Facade meshes for degenerate or huge stretched triangles (> 18m edge!)
            if (nm.Contains("Cut pieces") || nm.Contains("Frag_") || nm.Contains("Interiors") || nm.Contains("Benghazi Corniche"))
            {
                var M = mf.transform.localToWorldMatrix;
                var verts = mf.sharedMesh.vertices;
                var tris = mf.sharedMesh.triangles;
                int badTris = 0; float worstEdge = 0f; Vector3 worstPos = Vector3.zero;
                for (int k = 0; k + 2 < tris.Length; k += 3)
                {
                    var a = M.MultiplyPoint3x4(verts[tris[k]]);
                    var c = M.MultiplyPoint3x4(verts[tris[k + 1]]);
                    var e = M.MultiplyPoint3x4(verts[tris[k + 2]]);
                    float eMax = Mathf.Max(Vector3.Distance(a, c), Mathf.Max(Vector3.Distance(c, e), Vector3.Distance(e, a)));
                    if (eMax > 22f && Mathf.Max(a.y, Mathf.Max(c.y, e.y)) > 2f && Mathf.Min(a.y, Mathf.Min(c.y, e.y)) < 18f)
                    {
                        badTris++;
                        if (eMax > worstEdge) { worstEdge = eMax; worstPos = (a + c + e) / 3f; }
                    }
                }
                if (badTris > 0 && nm.Contains("Interiors"))
                    Debug.Log($"[audit-spike] {nm} | mat={mn} | bigTris={badTris} worstEdge={worstEdge:F1}m at={worstPos}");
            }
        }
        Debug.Log($"[audit] done, floating objects={floatCount}");
    }

    // One-shot surgical polish pass on Corniche.unity:
    // 1. Removes ALL sky-floating Breakwater boulders (y > 4.2m or minY > 1.8m)
    // 2. Removes orphan half-quad diagonal wall spike triangles from cut city meshes
    // 3. Upgrades 100% of civilian cars (SUVs & Sedans) with cleanly separated glossy glass panes + 4 shatterable lamps + per-part colliders
    // 4. Converts all materials to HDRP/Lit and saves Corniche.unity
    public static void PolishScene()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Corniche.unity");
        Physics.SyncTransforms();

        // 1. Remove ALL floating Breakwater boulders (real breakwater rocks sit on the shoreline y <= 3.8m, NEVER in the sky!)
        int bouldersRemoved = 0;
        var bw = GameObject.Find("Breakwater");
        if (bw)
        {
            for (int i = bw.transform.childCount - 1; i >= 0; i--)
            {
                var ch = bw.transform.GetChild(i);
                var rends = ch.GetComponentsInChildren<Renderer>(true);
                if (rends.Length == 0) continue;
                var b = rends[0].bounds;
                for (int r = 1; r < rends.Length; r++) b.Encapsulate(rends[r].bounds);
                if (b.min.y > 1.8f || b.max.y > 4.2f)
                {
                    Debug.Log($"[polish] removing sky-floating boulder at {b.center} (minY={b.min.y:F1}, maxY={b.max.y:F1})");
                    Object.DestroyImmediate(ch.gameObject);
                    bouldersRemoved++;
                }
            }
        }
        Debug.Log($"[polish] removed {bouldersRemoved} floating breakwater boulders");

        // 2. Clean orphan half-quad diagonal wall spike triangles in Benghazi Corniche *_cut meshes
        int spikesRemoved = 0, meshesCleaned = 0;
        var city = GameObject.Find("Benghazi Corniche");
        if (city)
        {
            static (int, int, int) QKey(Vector3 p) => (Mathf.RoundToInt(p.x * 50f), Mathf.RoundToInt(p.y * 50f), Mathf.RoundToInt(p.z * 50f));
            foreach (var mf in city.GetComponentsInChildren<MeshFilter>(false))
            {
                var mesh = mf.sharedMesh;
                if (!mesh || !mesh.name.Contains("_cut") || !mesh.isReadable) continue;
                var M = mf.transform.localToWorldMatrix;
                var v = mesh.vertices;
                bool any = false;
                var newSubs = new System.Collections.Generic.List<int[]>();
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var t = mesh.GetTriangles(s);
                    int triN = t.Length / 3;
                    var wp = new Vector3[t.Length];
                    for (int k = 0; k < t.Length; k++) wp[k] = M.MultiplyPoint3x4(v[t[k]]);
                    // Count how many triangles share each edge
                    var edgeCount = new System.Collections.Generic.Dictionary<((int, int, int), (int, int, int)), int>();
                    for (int ti = 0; ti < triN; ti++)
                    {
                        var k0 = QKey(wp[3 * ti]); var k1 = QKey(wp[3 * ti + 1]); var k2 = QKey(wp[3 * ti + 2]);
                        void AddE((int, int, int) a, (int, int, int) b)
                        {
                            var key = a.CompareTo(b) <= 0 ? (a, b) : (b, a);
                            edgeCount[key] = edgeCount.TryGetValue(key, out int c) ? c + 1 : 1;
                        }
                        AddE(k0, k1); AddE(k1, k2); AddE(k2, k0);
                    }
                    var keep = new System.Collections.Generic.List<int>(t.Length);
                    for (int ti = 0; ti < triN; ti++)
                    {
                        var p0 = wp[3 * ti]; var p1 = wp[3 * ti + 1]; var p2 = wp[3 * ti + 2];
                        var k0 = QKey(p0); var k1 = QKey(p1); var k2 = QKey(p2);
                        // Check if this is a large vertical wall triangle whose LONGEST (diagonal) edge is unshared!
                        float d01 = Vector3.Distance(p0, p1), d12 = Vector3.Distance(p1, p2), d20 = Vector3.Distance(p2, p0);
                        Vector3 ea = p0, eb = p1; var ka = k0; var kb = k1; float maxE = d01;
                        if (d12 > maxE) { maxE = d12; ea = p1; eb = p2; ka = k1; kb = k2; }
                        if (d20 > maxE) { maxE = d20; ea = p2; eb = p0; ka = k2; kb = k0; }
                        float dy = Mathf.Abs(ea.y - eb.y);
                        float dxz = Vector2.Distance(new Vector2(ea.x, ea.z), new Vector2(eb.x, eb.z));
                        var dKey = ka.CompareTo(kb) <= 0 ? (ka, kb) : (kb, ka);
                        bool unsharedDiag = edgeCount.TryGetValue(dKey, out int ec) && ec == 1;
                        // An orphaned half-quad wall spike has an unshared diagonal spanning >= 2.2m vertically AND >= 2.5m horizontally
                        if (unsharedDiag && dy > 2.2f && dxz > 2.5f && Mathf.Max(p0.y, Mathf.Max(p1.y, p2.y)) > 2.5f)
                        {
                            any = true; spikesRemoved++;
                            continue;
                        }
                        keep.Add(t[3 * ti]); keep.Add(t[3 * ti + 1]); keep.Add(t[3 * ti + 2]);
                    }
                    newSubs.Add(keep.ToArray());
                }
                if (any)
                {
                    for (int s = 0; s < newSubs.Count; s++) mesh.SetTriangles(newSubs[s], s);
                    EditorUtility.SetDirty(mesh);
                    if (mf.TryGetComponent<MeshCollider>(out var mc)) { mc.sharedMesh = null; mc.sharedMesh = mesh; }
                    meshesCleaned++;
                }
            }
        }
        Debug.Log($"[polish] removed {spikesRemoved} orphan half-quad wall spike triangles across {meshesCleaned} city meshes");

        // 3. Seal EVERY visible opaque City Detail kit facade wall & black window with a physical MeshCollider!
        //    (Previously kit facades had collide=false, allowing bullets & enemy LOS to pass straight through solid plaster walls!)
        int kitCollidersAdded = 0;
        var detail = GameObject.Find("City Detail");
        if (detail)
        {
            foreach (var mf in detail.GetComponentsInChildren<MeshFilter>(false))
            {
                if (!mf.sharedMesh || mf.GetComponent<Collider>()) continue;
                var mr = mf.GetComponent<MeshRenderer>();
                if (!mr || !mr.enabled || !mr.sharedMaterial) continue;
                string mn = mr.sharedMaterial.name;
                bool opaqueWallOrWindow = mn.StartsWith("Detail_KitPlaster") || mn == "Detail_KitBlock"
                    || mn == "Detail_KitDark" || mn == "Detail_KitGlass" || mn.StartsWith("Detail_KitShutter")
                    || mn == "Detail_KitShopShutter" || mn == "Detail_KitDoor" || mn == "Detail_KitTrim" || mn == "Detail_KitStone";
                if (!opaqueWallOrWindow) continue;
                var mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                kitCollidersAdded++;
            }
        }
        Debug.Log($"[polish] added {kitCollidersAdded} solid MeshColliders to opaque City Detail kit walls & black windows");

        // 4. Upgrade ALL civilian cars (SUVs & Sedans) with cleanly separated glossy glass panes + 4 shatterable lamps + per-part colliders
        int carsUpgraded = RealCars.UpgradeSceneCars();
        Debug.Log($"[polish] upgraded {carsUpgraded} parked cars");

        // 5. Save polished URP scene
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[polish] URP Corniche.unity polished and saved successfully!");
    }
}
