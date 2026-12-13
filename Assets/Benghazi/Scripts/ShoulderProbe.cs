using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

// Benghazi.exe -shoulderprobe [-shouldertag <tag>]: the hero's shoulders (owner, Dec 2026: "the two wings on top of his
// shoulders, ringed red"). Writes ../unity_shots_urp/shoulder_<tag>/:
//   preview_front / q_right / q_left / back / face   the set-up screen's man as the owner sees him, rifle at 45 deg
//   tps_ready / tps_ads / tps_sprint / tps_left      in the street, the shoulders from behind and the side
//   shoulder.log   per side: the silhouette's width every centimetre from 12 cm under the shoulder joint to 16 cm over
//                  it (the bump a wing makes), and the outermost points: their id, where they are in the bind pose, their
//                  weights by bone, what the pivot shapes move them by; all of it with HeroShoulder on and off
public class ShoulderProbe : MonoBehaviour
{
    static bool on;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (on || !System.Environment.CommandLine.Contains("-shoulderprobe")) return;
        on = true; var go = new GameObject("ShoulderProbe"); DontDestroyOnLoad(go); go.AddComponent<ShoulderProbe>();
    }

    StreamWriter log; string dir; int errors;
    void L(string s) { log.WriteLine(s); log.Flush(); }
    void OnLog(string msg, string st, LogType t) { if (t == LogType.Exception || t == LogType.Error) { errors++; if (errors <= 8) L("CONSOLE " + t + " " + msg); } }

    static string Arg(string name, string def)
    {
        var a = System.Environment.GetCommandLineArgs(); int i = System.Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length ? a[i + 1] : def;
    }

    IEnumerator Start()
    {
        dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../unity_shots_urp/shoulder_" + Arg("-shouldertag", "now")));
        Directory.CreateDirectory(dir); foreach (var f in Directory.GetFiles(dir)) File.Delete(f);
        log = new StreamWriter(Path.Combine(dir, "shoulder.log"));
        Application.logMessageReceived += OnLog;
        yield return new WaitForSecondsRealtime(1.5f);
        GameStart.DeployForTest(HeroRoster.MissionMode.VerticalSlice, 6);
        yield return new WaitForSeconds(3f);
        var pc = FindFirstObjectByType<PlayerController>(); if (!pc) { L("no player"); Finish(); yield break; }
        var ph = pc.GetComponent<PlayerHealth>(); if (ph) ph.invulnerable = true;
        foreach (var e in EnemyAI.All.ToList()) if (e) e.gameObject.SetActive(false);
        var wc = pc.GetComponent<WeaponController>(); var rig = FindFirstObjectByType<ThirdPersonCamera>();
        pc.externalInput = true; if (wc) { wc.externalInput = true; wc.SetView(false); } if (rig) rig.externalInput = true;
        yield return new WaitForSeconds(1f);

        // ---- the set-up screen, as in the owner's picture ----
        foreach (var (yaw, tag) in new[] { (0f, "front"), (40f, "q_right"), (-40f, "q_left"), (180f, "back") })
        {
            CharacterPreview.HoldYaw = yaw;
            for (int i = 0; i < 8; i++) { CharacterPreview.Picture(HeroRoster.Uniform, false); CharacterPreview.Aim(1.25f, 0.62f); yield return null; }
            CharacterPreview.Save(Path.Combine(dir, $"preview_{tag}.png"));
        }
        CharacterPreview.HoldYaw = 0f;
        for (int i = 0; i < 8; i++) { CharacterPreview.Picture(HeroRoster.Uniform, false); CharacterPreview.Aim(1.62f, 0.17f); yield return null; }
        CharacterPreview.Save(Path.Combine(dir, "preview_face.png"));
        CharacterPreview.HoldYaw = 0f;
        for (int i = 0; i < 6; i++) { CharacterPreview.Picture(HeroRoster.Uniform, false); CharacterPreview.Aim(1.25f, 0.62f); yield return null; }
        yield return new WaitForEndOfFrame();
        Forensics("preview (rifle at 45 deg)", CharacterPreview.Man);
        // the same with the pivot shapes off: what they add
        HeroShoulder.On = false;
        for (int i = 0; i < 4; i++) { CharacterPreview.Picture(HeroRoster.Uniform, false); CharacterPreview.Aim(1.25f, 0.62f); yield return null; }
        yield return new WaitForEndOfFrame();
        Forensics("preview, HeroShoulder off", CharacterPreview.Man);
        CharacterPreview.Save(Path.Combine(dir, "preview_front_pivotoff.png"));
        HeroShoulder.On = true;
        // the six outfits, front and back, the shoulders
        foreach (var (u, rolled, tag) in new[] { (SoldierUniform.Hero, false, "desert"), (SoldierUniform.Hero, true, "desert_rolled"), (SoldierUniform.Woodland, false, "wood"), (SoldierUniform.Woodland, true, "wood_rolled"), (SoldierUniform.Forest, false, "forest"), (SoldierUniform.Forest, true, "forest_rolled") })
            foreach (var (yaw, v) in new[] { (20f, "front"), (180f, "back") })
            {
                CharacterPreview.HoldYaw = yaw;
                for (int i = 0; i < 8; i++) { CharacterPreview.Picture(u, rolled); CharacterPreview.Aim(1.2f, 0.7f); yield return null; }
                CharacterPreview.Save(Path.Combine(dir, $"outfit_{tag}_{v}.png"));
            }
        CharacterPreview.HoldYaw = float.NaN;

        // ---- in the street ----
        var me = pc.transform;
        foreach (var st in new[] { "ready", "ads", "sprint" })
        {
            pc.aiming = st == "ads"; if (wc) wc.aimHeld = st == "ads"; pc.sprint = st == "sprint"; pc.moveInput = st == "sprint" ? Vector2.up : Vector2.zero;
            yield return new WaitForSeconds(st == "sprint" ? 1.4f : 1.0f);
            yield return new WaitForEndOfFrame();
            Forensics("street " + st, pc.GetComponentInChildren<Animator>().gameObject);
            yield return Shots("tps_" + st, me, pc.GetComponentInChildren<Animator>());
        }
        pc.aiming = false; if (wc) wc.aimHeld = false; pc.sprint = false; pc.moveInput = Vector2.zero;
        // the other shoulder
        if (wc) wc.supportShoulder = true;          // (held, as AutoTest does)
        yield return new WaitForSeconds(1.6f);
        yield return Shots("tps_left", me, pc.GetComponentInChildren<Animator>());
        L($"left shoulder now: {(wc ? wc.LeftShoulderNow : false)}");
        yield return new WaitForEndOfFrame();
        Forensics("street, on the left shoulder", pc.GetComponentInChildren<Animator>().gameObject);
        if (wc) wc.supportShoulder = false;
        Finish();
    }

    IEnumerator Shots(string tag, Transform me, Animator anim)
    {
        var F = me.forward; var R = me.right; var mid = anim.GetBoneTransform(HumanBodyBones.Neck).position - Vector3.up * 0.12f;
        yield return Render($"{tag}_front.png", mid + F * 1.6f + Vector3.up * 0.15f, mid);
        yield return Render($"{tag}_back.png", mid - F * 1.6f + Vector3.up * 0.25f, mid);
        yield return Render($"{tag}_qright.png", mid + F * 1.1f + R * 1.1f + Vector3.up * 0.15f, mid);
    }

    IEnumerator Render(string file, Vector3 from, Vector3 at, float fov = 34f)
    {
        yield return new WaitForEndOfFrame();
        var main = Camera.main; var go = new GameObject("probe camera"); var c = go.AddComponent<Camera>(); c.CopyFrom(main); c.fieldOfView = fov; c.enabled = false; c.nearClipPlane = 0.05f;
        go.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from));
        var rt = new RenderTexture(1000, 1000, 24); c.targetTexture = rt; c.Render();
        RenderTexture.active = rt; var tex = new Texture2D(1000, 1000, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1000, 1000), 0, 0); tex.Apply(); RenderTexture.active = null;
        File.WriteAllBytes(Path.Combine(dir, file), tex.EncodeToPNG()); c.targetTexture = null;
        Destroy(rt); Destroy(tex); Destroy(go);
    }

    // where every point of him is now, in his own frame (x his right, y up, z forward, from between his feet)
    void Forensics(string what, GameObject man)
    {
        if (!man) { L(what + ": no man"); return; }
        var smr = man.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.sharedMesh && r.sharedMesh.name.StartsWith("PlayerBodyHero"));
        if (!smr) { L(what + ": no hero body"); return; }
        var mesh = smr.sharedMesh; var baked = new Mesh(); smr.BakeMesh(baked, true);
        var root = man.transform; var toMan = root.worldToLocalMatrix * smr.transform.localToWorldMatrix;   // (12 Dec 2026: BakeMesh(m, true) is in the renderer's local frame - row 186)
        var pv = baked.vertices; for (int i = 0; i < pv.Length; i++) pv[i] = toMan.MultiplyPoint3x4(pv[i]);
        Destroy(baked);
        var bones = smr.bones; string Bn(int b) { var n = b >= 0 && b < bones.Length && bones[b] ? bones[b].name : "?"; int c = n.LastIndexOf(':'); return c >= 0 ? n.Substring(c + 1) : n; }
        var bw = mesh.boneWeights; var bind = mesh.vertices;
        // what the pivot shapes move each point by (bind space) at their weights now
        var shapeMove = new Vector3[bind.Length];
        for (int b = 0; b < mesh.blendShapeCount; b++)
        {
            if (!mesh.GetBlendShapeName(b).StartsWith("Pivot ")) continue; float wv = smr.GetBlendShapeWeight(b); if (Mathf.Abs(wv) < 0.01f) continue;
            var dv = new Vector3[bind.Length]; mesh.GetBlendShapeFrameVertices(b, 0, dv, null, null);
            for (int i = 0; i < dv.Length; i++) shapeMove[i] += dv[i] * (wv / 100f);
        }
        L($"==== {what}: {HeroShoulder.Info}");
        foreach (var (side, sg) in new[] { ("Left", -1f), ("Right", 1f) })
        {
            var armT = bones.FirstOrDefault(t => t && t.name.EndsWith(side + "Arm")); if (!armT) continue;
            var sj = root.InverseTransformPoint(armT.position);
            // the silhouette from the front: the widest point every centimetre, on this side, above the waist and outside the neck
            var sbW = new System.Text.StringBuilder($"  {side} joint at x {sj.x * 100:F1} y {sj.y * 100:F1} z {sj.z * 100:F1} cm; width from the middle by height (dy from the joint: cm out):");
            var widest = new Dictionary<int, int>();
            for (int i = 0; i < pv.Length; i++)
            {
                float x = pv[i].x * sg; if (x < 0.08f) continue; int h = Mathf.RoundToInt((pv[i].y - sj.y) * 100f); if (h < -12 || h > 16) continue;
                if (!widest.TryGetValue(h, out int j) || x > pv[j].x * sg) widest[h] = i;
            }
            foreach (var h in widest.Keys.OrderByDescending(k => k)) sbW.Append($" {h}:{pv[widest[h]].x * sg * 100:F1}");
            L(sbW.ToString());
            // the wing: how far the widest point over the shoulder (6 to 16 cm above the joint) stands past the upper arm's (6 under to 4 over)
            float Wd(int lo, int hi) { float b = 0; foreach (var kv in widest) if (kv.Key >= lo && kv.Key <= hi) b = Mathf.Max(b, pv[kv.Value].x * sg); return b; }
            float wing = Wd(6, 16) - Wd(-6, 4);
            L($"  {side} WING {wing * 100:F1} cm (over the joint {Wd(6, 16) * 100:F1}, the arm {Wd(-6, 4) * 100:F1}) - {(wing <= 0.005f ? "PASS" : "FAIL")}");
            // the outermost points over the joint: out and up together
            var top = Enumerable.Range(0, pv.Length).Where(i => pv[i].x * sg > 0.10f && pv[i].y > sj.y - 0.04f && pv[i].y < sj.y + 0.16f)
                .OrderByDescending(i => pv[i].x * sg + 0.5f * (pv[i].y - sj.y)).Take(12);
            foreach (int i in top)
            {
                var w = bw[i];
                string ws = string.Join(" ", new[] { (w.boneIndex0, w.weight0), (w.boneIndex1, w.weight1), (w.boneIndex2, w.weight2), (w.boneIndex3, w.weight3) }.Where(p => p.Item2 > 0.005f).Select(p => $"{Bn(p.Item1)} {p.Item2:F2}"));
                var bp = bind[i] - (Vector3)(smr.rootBone ? Vector3.zero : Vector3.zero);
                L($"    #{i}: now out {pv[i].x * sg * 100:F1} up {(pv[i].y - sj.y) * 100:F1} fwd {(pv[i].z - sj.z) * 100:F1} cm (from the joint) | bind {bp.x * 100:F1},{bp.y * 100:F1},{bp.z * 100:F1} | {ws} | pivot shapes move it {shapeMove[i].x * 100:F1},{shapeMove[i].y * 100:F1},{shapeMove[i].z * 100:F1} cm");
            }
        }
    }

    void Finish()
    {
        L($"console: {errors} errors / exceptions");
        log.Close(); Application.Quit();
    }
}
