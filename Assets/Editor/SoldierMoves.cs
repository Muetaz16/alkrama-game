// The soldier's second set of moves (Mixamo, Dec 2026): lying prone (down, up, idle, crawl both ways, turning,
// firing, reloading), turning on the spot standing and crouched, a rifle reload and a grenade throw for the
// upper body, a running slide and a vault.
//   Unity.exe -batchmode -quit -projectPath <proj> -executeMethod SoldierSetup.Moves
// imports the clips, rebuilds the animator and puts it back on the player prefab (nothing else is touched).
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public static partial class SoldierSetup
{
    // played once, not looped
    static readonly HashSet<string> OneShot = new()
    { "kneel to prone", "prone to kneel", "reload", "prone reload", "throw grenade", "running slide", "vault" };
    // travel and turning taken out of the clip: the code moves and turns him
    static readonly HashSet<string> FreeRoot = new()
    {
        "turn left", "turn right", "crouching turn left", "crouching turn right", "prone turn left", "prone turn right",
        "running slide", "vault", "kneel to prone", "prone to kneel",
    };

    public static void Moves()
    {
        ImportClips();
        var ac = BuildController();
        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        root.GetComponentInChildren<Animator>().runtimeAnimatorController = ac;
        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        PrefabUtility.UnloadPrefabContents(root);
        AssetDatabase.SaveAssets();
        Debug.Log("[moves] done");
    }

    // What the timing of a clip is, sampled on the soldier: when the right hand moves fastest (a throw lets go
    // there), and when the hips are highest (the top of a vault). Logged, and used to time the states.
    public struct ClipTiming { public float length, release, hipsTop, hipsLow, hipsHigh, upFrom, upTo; }
    static readonly Dictionary<string, ClipTiming> timings = new();

    static ClipTiming Timing(string name)
    {
        if (timings.TryGetValue(name, out var have)) return have;
        var clip = Clip(name);
        var go = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Model));
        var anim = go.GetComponent<Animator>();
        var hips = anim.GetBoneTransform(HumanBodyBones.Hips); var hand = anim.GetBoneTransform(HumanBodyBones.RightHand);
        var t = new ClipTiming { length = clip.length, hipsLow = float.MaxValue, hipsHigh = float.MinValue };
        int n = Mathf.Max(8, Mathf.RoundToInt(clip.length * 60));
        Vector3 prevHand = Vector3.zero; float best = 0;
        var ys = new float[n + 1];
        AnimationMode.StartAnimationMode();
        try
        {
            for (int i = 0; i <= n; i++)
            {
                float time = clip.length * i / n;
                AnimationMode.BeginSampling();
                AnimationMode.SampleAnimationClip(go, clip, time);
                AnimationMode.EndSampling();
                var hp = go.transform.InverseTransformPoint(hips.position); var hd = go.transform.InverseTransformPoint(hand.position);
                ys[i] = hp.y;
                if (hp.y < t.hipsLow) t.hipsLow = hp.y;
                if (hp.y > t.hipsHigh) { t.hipsHigh = hp.y; t.hipsTop = time; }
                if (i > 0) { float v = (hd - prevHand).magnitude * n / clip.length; if (v > best) { best = v; t.release = time; } }
                prevHand = hd;
            }
        }
        finally { AnimationMode.StopAnimationMode(); Object.DestroyImmediate(go); }
        // the stretch where the hips are well up (off the ground, over the box)
        float mid = (t.hipsLow + t.hipsHigh) * 0.5f; int a = -1, b = -1;
        for (int i = 0; i <= n; i++) if (ys[i] > mid) { if (a < 0) a = i; b = i; }
        t.upFrom = a < 0 ? 0 : clip.length * a / n; t.upTo = b < 0 ? clip.length : clip.length * b / n;
        Debug.Log($"[moves] {name}: {t.length:F2} s, hips {t.hipsLow:F2}..{t.hipsHigh:F2} (top at {t.hipsTop:F2} s, up {t.upFrom:F2}-{t.upTo:F2} s), right hand fastest at {t.release:F2} s");
        timings[name] = t;
        return t;
    }

    public static void MeasureMoves()
    {
        ImportClips();
        foreach (var n in OneShot.Concat(FreeRoot).Concat(new[] { "prone idle", "prone forward", "prone backward", "prone firing", "idle aiming", "idle crouching" }).Distinct()) Timing(n);
    }
}
