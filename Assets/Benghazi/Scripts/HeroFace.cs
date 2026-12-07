using System.Collections.Generic;
using UnityEngine;

// His face moves (owner, Dec 2026). The body's mesh carries five shapes (HeroFit.Shapes: BrowRaise, BrowFurrow, Squint,
// Smile, JawSet, Blink, JawOpen); this drives them on every body that has them - the player, his comrades, the man on show before the
// stage. Aiming: brows down, eyes narrowed, jaw set. Running: jaw set. At ease: a little life - the brows lift and settle,
// the eyes narrow a touch, now and then the corner of a smile. Weights only (0-100): no bone, no pose, nothing else.
public class HeroFace : MonoBehaviour
{
    /// <summary>A probe holds his face still in one expression: shape name -> weight (null: alive as usual).</summary>
    public static Dictionary<string, float> Hold;
    // (owner, Dec 2026, "the eyes": beside his photograph his eyes stood wide open, the white over the iris showing; in it the
    // upper lid lies over the top of the iris - a calm, heavy look. At rest the lid is a fifth of the way down.)
    public const float RestLid = 20f;
    static readonly string[] Names = { "BrowRaise", "BrowFurrow", "Squint", "Smile", "JawSet", "Blink", "JawOpen" };

    class Face { public SkinnedMeshRenderer r; public int[] idx; public PlayerController pc; public float[] w = new float[7]; public float seed; public float nextBlink, blinkT = 1f; }
    readonly List<Face> faces = new List<Face>(); float nextLook;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Begin()
    {
        var go = new GameObject("Hero face") { hideFlags = HideFlags.HideInHierarchy }; DontDestroyOnLoad(go); go.AddComponent<HeroFace>();
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Hold = null; }

    void Look()
    {
        faces.RemoveAll(f => !f.r);
        foreach (var r in FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            var m = r.sharedMesh; if (!m || m.blendShapeCount < Names.Length || faces.Exists(f => f.r == r)) continue;
            var f = new Face { r = r, idx = new int[Names.Length], pc = r.GetComponentInParent<PlayerController>(), seed = faces.Count * 3.71f };
            bool all = true; for (int k = 0; k < Names.Length; k++) { f.idx[k] = m.GetBlendShapeIndex(Names[k]); all &= f.idx[k] >= 0; }
            if (all) faces.Add(f);
        }
    }

    void LateUpdate()
    {
        if (Time.unscaledTime >= nextLook) { nextLook = Time.unscaledTime + 1.5f; Look(); }
        float t = Time.unscaledTime, dt = Time.unscaledDeltaTime;
        foreach (var f in faces)
        {
            if (!f.r || !f.r.enabled) continue;
            float a = t * 0.31f + f.seed, lift = Mathf.Max(0, Mathf.PerlinNoise(a, 3.1f) - 0.55f) * 2.2f, smile = Mathf.Max(0, Mathf.PerlinNoise(a * 0.6f, 9.7f) - 0.68f) * 3.1f;
            float brow = 22f * lift, furrow = 0f, squint = 8f + 10f * Mathf.PerlinNoise(a * 1.7f, 5.3f), sm = 55f * smile, jaw = 0f;
            if (f.pc)
            {
                if (f.pc.aiming) { furrow = 70f; squint = 62f; jaw = 45f; brow = 0f; sm = 0f; }
                else if (f.pc.Sprinting) { furrow = 30f; squint = 25f; jaw = 60f; brow = 0f; sm = 0f; }
            }
            // he blinks: every three to six seconds, shut in 60 ms and open again in 110; he breathes through his mouth when he runs
            if (t >= f.nextBlink) { f.blinkT = 0f; f.nextBlink = t + 3f + 3f * Mathf.PerlinNoise(t * 0.7f, f.seed); }
            f.blinkT += dt; float blink = f.blinkT < 0.06f ? f.blinkT / 0.06f : Mathf.Clamp01(1f - (f.blinkT - 0.06f) / 0.11f);
            float open = f.pc && f.pc.Sprinting && !f.pc.aiming ? 22f + 10f * Mathf.Sin(t * 5.2f) : 0f;
            float[] want = { brow, furrow, squint, sm, jaw, Mathf.Max(RestLid, 100f * blink), open };
            for (int k = 0; k < 7; k++)
            {
                float target = Hold != null ? (Hold.TryGetValue(Names[k], out float hv) ? hv : 0f) : want[k];
                if (k == 5) target = Mathf.Max(target, RestLid);
                f.w[k] = Hold != null || k == 5 ? target : Mathf.MoveTowards(f.w[k], target, dt * 260f);
                if (Mathf.Abs(f.r.GetBlendShapeWeight(f.idx[k]) - f.w[k]) > 0.05f) f.r.SetBlendShapeWeight(f.idx[k], f.w[k]);
            }
        }
    }
}
