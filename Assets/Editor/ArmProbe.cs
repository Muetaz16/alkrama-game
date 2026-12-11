using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// The arm's outline (owner, 11 Dec 2026, the picture of the preview with the circles: "a lump under the shoulder,
// wider than the deltoid"): the player's prefab dressed, in the T and in the standing rifle pose ("idle aiming"), each
// upper arm cut in slices from the top of the shoulder to the elbow; per slice the outline from the front (how far out
// past the shoulder joint, along his right/left) and the radius round the arm's axis on its outer and back half. And
// pictures of the upper body: front, 3/4 each side, side; sleeves rolled and long.
//   ARMPROBE_TAG=before|after  Unity -batchmode -quit -projectPath <proj> -executeMethod ArmProbe.Run
//   -> D:/Alkarama/unity_shots_urp/armprobe.log (appended), arm_<tag>_<sleeves>_<pose>_<view>.png
public static class ArmProbe
{
    const string Dir = "D:/Alkarama/unity_shots_urp";
    public static readonly float[] Slices = { 0.05f, 0.15f, 0.22f, 0.26f, 0.30f, 0.35f, 0.40f, 0.45f, 0.50f, 0.55f, 0.62f, 0.70f, 0.95f };

    public static void Run()
    {
        var tag = System.Environment.GetEnvironmentVariable("ARMPROBE_TAG") ?? "now";
        var log = new StreamWriter(Path.Combine(Dir, "armprobe.log"), true);
        try
        {
            log.WriteLine($"==== {tag} {System.DateTime.Now:HH:mm}");
            foreach (var rolled in new[] { true, false })
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
                var man = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(SoldierSetup.PrefabPath));
                var anim = man.GetComponentInChildren<Animator>();
                SoldierUniform.Dress(anim.gameObject, SoldierUniform.Hero, rolled);
                CharacterHeads.Wear(anim.gameObject, "hero_0_main");
                var body = CharacterHeads.Body(anim.gameObject);
                int sd = body.sharedMesh.GetBlendShapeIndex("SleevesDown");
                log.WriteLine($"-- sleeves {(rolled ? "rolled" : "long")}: SleevesDown {(sd >= 0 ? body.GetBlendShapeWeight(sd) : -1)}");
                var clips = anim.runtimeAnimatorController ? anim.runtimeAnimatorController.animationClips : new AnimationClip[0];
                var clip = clips.FirstOrDefault(c => c.name.ToLower().Contains("idle") && c.name.ToLower().Contains("aim") && !c.name.ToLower().Contains("crouch")) ?? clips.FirstOrDefault(c => c.name.ToLower().Contains("idle"));
                if (rolled) log.WriteLine($"   clips: {string.Join(", ", clips.Select(c => c.name).Distinct())}; the pose from: {(clip ? clip.name : "none")}");
                foreach (var pose in new[] { "T", "rifle" })
                {
                    if (pose == "rifle") { if (!clip) { log.WriteLine("no idle clip"); continue; } AnimationMode.StartAnimationMode(); AnimationMode.SampleAnimationClip(anim.gameObject, clip, 0.5f); }
                    // (the shoulder's corrective shapes, as the game sets them after the pose: HeroShoulder's LateUpdate)
                    HeroShoulder.Attach(body); var hs = body.GetComponent<HeroShoulder>();
                    if (hs) typeof(HeroShoulder).GetMethod("LateUpdate", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(hs, null);
                    log.WriteLine($"   {pose}: the shoulder's shapes {(hs ? HeroShoulder.Info : "none")}");
                    Measure(log, man, anim, body, pose);
                    Shots(man, anim, $"{tag}_{(rolled ? "rolled" : "long")}_{pose}");
                    if (pose == "rifle") AnimationMode.StopAnimationMode();
                }
                Object.DestroyImmediate(man);
            }
        }
        catch (System.Exception e) { log.WriteLine("ERROR " + e); }
        finally { log.Close(); }
    }

    static void Measure(StreamWriter log, GameObject man, Animator anim, SkinnedMeshRenderer body, string pose)
    {
        var baked = new Mesh(); body.BakeMesh(baked, true);
        var lv = baked.vertices; var M = body.transform.localToWorldMatrix; var w = new Vector3[lv.Length];
        for (int i = 0; i < lv.Length; i++) w[i] = M.MultiplyPoint3x4(lv[i]);
        var bw = body.sharedMesh.boneWeights; var bones = body.bones; var uv = body.sharedMesh.uv;
        foreach (var (side, armB, foreB) in new[] { ("right", HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm), ("left", HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm) })
        {
            Transform A = anim.GetBoneTransform(armB), F = anim.GetBoneTransform(foreB);
            var ids = new HashSet<int>(new[] { System.Array.IndexOf(bones, A), System.Array.IndexOf(bones, F) });
            float Share(BoneWeight b) => (ids.Contains(b.boneIndex0) ? b.weight0 : 0) + (ids.Contains(b.boneIndex1) ? b.weight1 : 0) + (ids.Contains(b.boneIndex2) ? b.weight2 : 0) + (ids.Contains(b.boneIndex3) ? b.weight3 : 0);
            Vector3 S = A.position, E = F.position, u = (E - S).normalized; float L = (E - S).magnitude;
            var outDir = side == "right" ? man.transform.right : -man.transform.right;
            // (the outline seen from the front: the farthest any point stands from the arm's axis on its outer side, the side
            // turned off the trunk, square to the axis; and the same behind (triceps) and in front (biceps))
            Vector3 nOut = (outDir - u * Vector3.Dot(outDir, u)).normalized, nBack = Vector3.ProjectOnPlane(-man.transform.forward, u).normalized, nFront = -nBack;
            var sb = new System.Text.StringBuilder($"   {pose} {side}: upper arm {L * 100:F1} cm; outer / back / front from the axis (mm):");
            var o = new float[Slices.Length]; var bk = new float[Slices.Length]; var where = new string[Slices.Length];
            // the slice is cut through the triangles, not read off the vertices: on the outer line the mesh has a vertex every
            // 1-2 cm, so a slice between two read 15 mm short - a groove that is not on the surface (a triangle's edge runs
            // straight between them)
            var tri = body.sharedMesh.triangles;
            (float o, float b, float f, int i) Cut(float t0)
            {
                float bo = -1, bb = -1, bf = -1; int bi = -1; float h = t0 * L;
                for (int k = 0; k < tri.Length; k += 3)
                {
                    int i0 = tri[k], i1 = tri[k + 1], i2 = tri[k + 2];
                    if (Share(bw[i0]) + Share(bw[i1]) + Share(bw[i2]) < 1.5f) continue;
                    float h0 = Vector3.Dot(w[i0] - S, u) - h, h1 = Vector3.Dot(w[i1] - S, u) - h, h2 = Vector3.Dot(w[i2] - S, u) - h;
                    if ((h0 > 0 && h1 > 0 && h2 > 0) || (h0 < 0 && h1 < 0 && h2 < 0)) continue;
                    foreach (var (pa, pb, ha, hb) in new[] { (i0, i1, h0, h1), (i1, i2, h1, h2), (i2, i0, h2, h0) })
                    {
                        if ((ha > 0) == (hb > 0) && ha != 0) continue;
                        var q = Vector3.Lerp(w[pa], w[pb], Mathf.Abs(ha - hb) < 1e-9f ? 0f : ha / (ha - hb));
                        var r = q - S - u * h; if (r.magnitude > 0.13f) continue;
                        float a = Vector3.Dot(r, nOut); if (a > bo) { bo = a; bi = pa; }
                        bb = Mathf.Max(bb, Vector3.Dot(r, nBack)); bf = Mathf.Max(bf, Vector3.Dot(r, nFront));
                    }
                }
                return (bo, bb, bf, bi);
            }
            for (int k = 0; k < Slices.Length; k++)
            {
                var (bo, bb, bf, bi) = Cut(Slices[k]);
                o[k] = bo; bk[k] = bb; where[k] = bi >= 0 ? $"uv({uv[bi].x:F3},{uv[bi].y:F3})" : "-";
                sb.Append($" {Slices[k]:F2}: {bo * 1000:F0}/{bb * 1000:F0}/{bf * 1000:F0}");
            }
            // every centimetre of t from the cap to past the middle: the outline, its biggest rise under the deltoid (a lump)
            // and its deepest dip under both its neighbours (a groove)
            var fine = new List<float>(); for (float t0 = 0.10f; t0 <= 0.605f; t0 += 0.01f) fine.Add(Cut(t0).o);
            float rise = 0, dip = 0; float tr = 0, td = 0;
            for (int j = 0; j < fine.Count; j++)
            {
                float t0 = 0.10f + 0.01f * j; if (t0 < 0.17f) continue;
                float peak = fine.Take(j).Skip(5).DefaultIfEmpty(0).Max(); if (fine[j] - peak > rise) { rise = fine[j] - peak; tr = t0; }
                float before = fine.Skip(Mathf.Max(0, j - 6)).Take(Mathf.Min(6, j)).DefaultIfEmpty(0).Max(), after = fine.Skip(j + 1).Take(6).DefaultIfEmpty(0).Max();
                float d = Mathf.Min(before, after) - fine[j]; if (d > dip) { dip = d; td = t0; }
            }
            log.WriteLine($"   {pose} {side}: the outline every 0.01 from 0.10: {string.Join(" ", fine.Select(x => (x * 1000).ToString("F0")))}; rising over the deltoid {rise * 1000:F1} mm at {tr:F2}; the deepest groove {dip * 1000:F1} mm at {td:F2}");
            log.WriteLine(sb.ToString());
            float del = Mathf.Max(o[1], o[2] * 0f), delB = bk[1];
            var lower = Enumerable.Range(0, Slices.Length).Where(k => Slices[k] >= 0.22f && Slices[k] <= 0.55f).ToArray();
            int worst = lower.OrderByDescending(k => o[k]).First();
            log.WriteLine($"   {pose} {side}: deltoid (0.15) {del * 1000:F0} mm out; the widest of 0.22-0.55 is at {Slices[worst]:F2}: {o[worst] * 1000:F0} mm ({(o[worst] - del) * 1000:+0;-0} mm against the deltoid), its point {where[worst]}; behind: deltoid {delB * 1000:F0}, widest below {lower.Max(k => bk[k]) * 1000:F0} mm");
        }
        Object.DestroyImmediate(baked);
    }

    static void Shots(GameObject man, Animator anim, string name)
    {
        var lg = new GameObject("sun").AddComponent<Light>(); lg.type = LightType.Directional; lg.intensity = 1.5f;
        var cg = new GameObject("cam"); var cam = cg.AddComponent<Camera>(); cam.fieldOfView = 24; cam.nearClipPlane = 0.05f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.08f, 0.08f, 0.1f);
        var rt = new RenderTexture(600, 600, 24); cam.targetTexture = rt;
        var c = anim.GetBoneTransform(HumanBodyBones.UpperChest) ?? anim.GetBoneTransform(HumanBodyBones.Chest);
        var at = c.position + Vector3.up * 0.02f; var f = man.transform.forward; var r = man.transform.right;
        // (the skinned parts baked in the pose and drawn as plain meshes: in the editor a skinned mesh is not redrawn after a sample)
        var stand = new List<(Renderer, GameObject)>();
        foreach (var sk in man.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!sk.enabled || !sk.gameObject.activeInHierarchy) continue;
            var m = new Mesh(); sk.BakeMesh(m, true); var g = new GameObject("baked " + sk.name); g.transform.SetPositionAndRotation(sk.transform.position, sk.transform.rotation);
            g.AddComponent<MeshFilter>().sharedMesh = m; var mr = g.AddComponent<MeshRenderer>(); mr.sharedMaterials = sk.sharedMaterials;
            var pb = new MaterialPropertyBlock(); sk.GetPropertyBlock(pb); mr.SetPropertyBlock(pb); sk.enabled = false; stand.Add((sk, g));
        }
        foreach (var (view, dir) in new[] { ("front", f), ("q34right", (f + r).normalized), ("q34left", (f - r).normalized), ("side", r) })
        {
            cg.transform.position = at + dir * 2.0f; cg.transform.LookAt(at);
            lg.transform.rotation = Quaternion.LookRotation(-dir + Vector3.down * 0.6f + r * 0.3f);
            cam.Render(); RenderTexture.active = rt; var t = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); t.Apply(); RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(Dir, $"arm_{name}_{view}.png"), t.EncodeToPNG()); Object.DestroyImmediate(t);
        }
        Object.DestroyImmediate(lg.gameObject); Object.DestroyImmediate(cg); rt.Release();
        foreach (var (sk, g) in stand) { sk.enabled = true; Object.DestroyImmediate(g.GetComponent<MeshFilter>().sharedMesh); Object.DestroyImmediate(g); }
    }
}
