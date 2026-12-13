using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

// THE HERO'S ARMS MADE LEANER (owner, 12 Dec 2026, the Bazaza brief, axis 5: "the forearms, biceps and triceps 12-15%
// leaner, the muscle kept"). One body for every hero and every outfit (PlayerBodyHero: the sleeves long or rolled are its
// sheet's paint, the first-person arms a copy of it), so its points are moved once here: every point of an upper arm or
// a forearm drawn in toward the bone's own line - its radial distance only, never along the bone (the arm keeps its
// length) - by 0.865 (13.5%), eased in from the shoulder's cap (the deltoid kept round: no waist where the arm meets it)
// and out again to 1.0 at the wrist (the glove's cuff and the sleeve's hem meet it as before). A point shared with the
// chest or the hand moves by its arm's share of its weights. Moving points along a line keeps every fold of the muscle
// (no smoothing): the normals and the sheets are the same.
//   Unity -batchmode -quit -projectPath <proj> -executeMethod HeroArms.Slim          (once: a stamp file keeps it once)
//   HeroArms.Measure: the measure alone (perimeters at the middle of the upper arm and the forearm), into heroarms.log
public static class HeroArms
{
    const string MeshPath = "Assets/Benghazi/Characters/Player/PlayerBodyHero.asset";
    const string Stamp = "Assets/Benghazi/Characters/Player/PlayerBodyHero.arms_slim.txt";
    const string Log = "D:/Alkarama/unity_shots_urp/heroarms.log";
    public const float K = 0.98f;          // (a second pass, 12 Dec 2026: the first, x0.865, left the upper arm 11.7% leaner - under the 12%; together x0.848)

    struct Arm { public int up, lo, hand; public Vector3 s, e, w; }

    static bool Load(out Mesh m, out Arm[] arms, out string why)
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath); m = mesh; arms = null; why = "";
        if (!mesh) { why = "no PlayerBodyHero.asset"; return false; }
        var root = PrefabUtility.LoadPrefabContents(SoldierSetup.PrefabPath);
        try
        {
            var smr = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.sharedMesh == mesh);
            var an = root.GetComponentInChildren<Animator>();
            if (!smr || !an || !an.isHuman) { why = "no skinned body or no human rig on the player prefab"; return false; }
            var bp = mesh.bindposes; var bones = smr.bones;
            int Ix(HumanBodyBones h) { var t = an.GetBoneTransform(h); return t ? System.Array.IndexOf(bones, t) : -1; }
            Vector3 At(int i) => bp[i].inverse.MultiplyPoint3x4(Vector3.zero);          // the bone's joint in the mesh's own frame
            arms = new Arm[2];
            for (int sd = 0; sd < 2; sd++)
            {
                var a = new Arm
                {
                    up = Ix(sd == 0 ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm),
                    lo = Ix(sd == 0 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm),
                    hand = Ix(sd == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand)
                };
                if (a.up < 0 || a.lo < 0 || a.hand < 0) { why = "an arm bone not among the body's bones"; return false; }
                a.s = At(a.up); a.e = At(a.lo); a.w = At(a.hand); arms[sd] = a;
            }
            return true;
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    static float W(BoneWeight b, int i) => (b.boneIndex0 == i ? b.weight0 : 0) + (b.boneIndex1 == i ? b.weight1 : 0) + (b.boneIndex2 == i ? b.weight2 : 0) + (b.boneIndex3 == i ? b.weight3 : 0);

    /// <summary>The perimeter (mm) of the arm's cross-section at t along a segment: the points within 1.5 cm of that plane
    /// with most of their weight on the arm, laid out round the axis, their convex outline's length.</summary>
    static float Perimeter(Vector3[] v, BoneWeight[] bw, int bone, Vector3 a, Vector3 b, float t)
    {
        var ax = (b - a).normalized; var c = a + (b - a) * t; var u = Vector3.Cross(ax, Mathf.Abs(ax.y) < 0.9f ? Vector3.up : Vector3.forward).normalized; var w = Vector3.Cross(ax, u);
        var pts = new System.Collections.Generic.List<Vector2>();
        for (int i = 0; i < v.Length; i++)
        {
            if (W(bw[i], bone) < 0.5f) continue; var d = v[i] - c; if (Mathf.Abs(Vector3.Dot(d, ax)) > 0.015f) continue;
            pts.Add(new Vector2(Vector3.Dot(d, u), Vector3.Dot(d, w)));
        }
        if (pts.Count < 6) return -1f;
        pts.Sort((p, q) => Mathf.Atan2(p.y, p.x).CompareTo(Mathf.Atan2(q.y, q.x)));
        // the outline: per 10 deg the farthest point (a sleeve's inner layer or a fold behind is not the outline)
        var ring = new Vector2[36]; var have = new bool[36];
        foreach (var p in pts) { int k = Mathf.Clamp((int)((Mathf.Atan2(p.y, p.x) + Mathf.PI) / (2 * Mathf.PI) * 36), 0, 35); if (!have[k] || p.sqrMagnitude > ring[k].sqrMagnitude) { ring[k] = p; have[k] = true; } }
        var r = Enumerable.Range(0, 36).Where(k => have[k]).Select(k => ring[k]).ToList(); if (r.Count < 6) return -1f;
        float per = 0; for (int i = 0; i < r.Count; i++) per += (r[(i + 1) % r.Count] - r[i]).magnitude;
        return per * 1000f;
    }

    static string Report(Mesh m, Arm[] arms, string tag)
    {
        var v = m.vertices; var bw = m.boneWeights; var sb = new StringBuilder();
        for (int sd = 0; sd < 2; sd++)
        {
            var a = arms[sd];
            sb.Append($"{tag} {(sd == 0 ? "left" : "right")}: upper arm (biceps / triceps) at its middle {Perimeter(v, bw, a.up, a.s, a.e, 0.5f):F0} mm round, forearm at 40% {Perimeter(v, bw, a.lo, a.e, a.w, 0.4f):F0} mm round, at the wrist 92% {Perimeter(v, bw, a.lo, a.e, a.w, 0.92f):F0} mm; upper arm {Vector3.Distance(a.s, a.e) * 1000:F0} mm long, forearm {Vector3.Distance(a.e, a.w) * 1000:F0} mm\n");
        }
        return sb.ToString();
    }

    [MenuItem("Tools/Hero: measure the arms")]
    public static void Measure()
    {
        if (!Load(out var m, out var arms, out var why)) { File.AppendAllText(Log, "measure: " + why + "\n"); Debug.LogError("[hero arms] " + why); return; }
        var r = Report(m, arms, "now"); File.AppendAllText(Log, r); Debug.Log("[hero arms] " + r);
    }

    // (owner, 12 Dec 2026, the closing brief: the forearm came out 15.2% leaner, over the 12-15%: let out x1.015 on the forearm
    //  alone, eased in from the elbow and out to the wrist as the slimming was - to about 14%; once, its own stamp)
    public const float KF = 1.015f;
    [MenuItem("Tools/Hero: let the forearms out a little")]
    public static void Forearm()
    {
        var stamp = Stamp.Replace(".arms_slim.txt", ".arms_forearm.txt");
        if (File.Exists(stamp)) { File.AppendAllText(Log, "forearms already let out (" + File.ReadAllText(stamp).Trim() + ")\n"); return; }
        if (!Load(out var m, out var arms, out var why)) { File.AppendAllText(Log, "forearm: " + why + "\n"); return; }
        var before = Report(m, arms, "before");
        var v = m.vertices; var bw = m.boneWeights; int moved = 0; float maxMove = 0;
        for (int i = 0; i < v.Length; i++)
            for (int sd = 0; sd < 2; sd++)
            {
                var a = arms[sd]; float wu = W(bw[i], a.up), wl = W(bw[i], a.lo); if (wl < 0.02f || wl < wu) continue;
                Vector3 s = a.e, e = a.w; float t = Vector3.Dot(v[i] - s, e - s) / (e - s).sqrMagnitude;
                float f = Mathf.Lerp(1f, KF, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.0f, 0.15f, t))); f = Mathf.Lerp(f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.70f, 0.97f, t)));
                f = 1f + (f - 1f) * Mathf.Clamp01(wl);
                var ax = (e - s).normalized; var c = s + ax * Vector3.Dot(v[i] - s, ax);
                var nv = c + (v[i] - c) * f; float mv = (nv - v[i]).magnitude; if (mv > 1e-6f) { moved++; maxMove = Mathf.Max(maxMove, mv); }
                v[i] = nv; break;
            }
        m.vertices = v; m.RecalculateBounds(); EditorUtility.SetDirty(m); AssetDatabase.SaveAssets();
        var after = Report(m, arms, "after");
        File.WriteAllText(stamp, $"{System.DateTime.Now:yyyy-MM-dd HH:mm} x{KF} {moved} forearm points, the most {maxMove * 1000:F1} mm\n");
        var line = before + after + $"forearm: {moved} points let out x{KF}, the most {maxMove * 1000:F1} mm\n";
        File.AppendAllText(Log, line); Debug.Log("[hero arms] " + line);
    }

    [MenuItem("Tools/Hero: make the arms leaner")]
    public static void Slim()
    {
        if (File.Exists(Stamp)) { File.AppendAllText(Log, "already lean (" + File.ReadAllText(Stamp).Trim() + ")\n"); return; }
        if (!Load(out var m, out var arms, out var why)) { File.AppendAllText(Log, "slim: " + why + "\n"); Debug.LogError("[hero arms] " + why); return; }
        var before = Report(m, arms, "before");
        var v = m.vertices; var bw = m.boneWeights; int moved = 0; float maxMove = 0;
        for (int i = 0; i < v.Length; i++)
        {
            for (int sd = 0; sd < 2; sd++)
            {
                var a = arms[sd]; float wu = W(bw[i], a.up), wl = W(bw[i], a.lo); float share = wu + wl; if (share < 0.02f) continue;
                Vector3 s, e; float f;
                if (wu >= wl)
                {
                    s = a.s; e = a.e; float t = Vector3.Dot(v[i] - s, e - s) / (e - s).sqrMagnitude;
                    f = Mathf.Lerp(1f, K, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.02f, 0.32f, t)));          // the deltoid's cap kept, eased in over the top third
                }
                else
                {
                    s = a.e; e = a.w; float t = Vector3.Dot(v[i] - s, e - s) / (e - s).sqrMagnitude;
                    f = Mathf.Lerp(K, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.70f, 0.97f, t)));          // back to 1.0 at the wrist: the cuff and the glove meet it
                }
                f = 1f - (1f - f) * Mathf.Clamp01(share);
                var ax = (e - s).normalized; var c = s + ax * Vector3.Dot(v[i] - s, ax); var radial = v[i] - c;
                var nv = c + radial * f; float mv = (nv - v[i]).magnitude; if (mv > 1e-6f) { moved++; maxMove = Mathf.Max(maxMove, mv); }
                v[i] = nv; break;
            }
        }
        m.vertices = v; m.RecalculateBounds(); EditorUtility.SetDirty(m); AssetDatabase.SaveAssets();
        var after = Report(m, arms, "after");
        File.WriteAllText(Stamp, $"{System.DateTime.Now:yyyy-MM-dd HH:mm} x{K} {moved} points, the most {maxMove * 1000:F1} mm\n");
        var line = before + after + $"slim: {moved} points moved toward their bone's line by x{K}, the most {maxMove * 1000:F1} mm\n";
        File.AppendAllText(Log, line); Debug.Log("[hero arms] " + line);
    }
}
