using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// THE LOOK, IN ONE PLACE (owner, Dec 2026, the documentary-look brief: "one source of truth"). Before it the picture had
// two masters: CinematicLook (editor) wrote a grade, the shadows and the occlusion into the assets, and TimeOfDay (run
// time) laid its own grade over it at priority 40 - the asset's saturation, exposure and contrast were never seen, and
// nobody could say from one file what the game looked like. Now every number of the look is here:
//   TimeOfDay       takes the grade per time of day from here (and the sun's colour, as a colour temperature)
//   LookStandard    puts the occlusion and the shadows' biases and splits into the pipeline when the game starts
//   CinematicLook / CharacterLookSetup (editor) write the same numbers into the assets, so the editor shows the game
// "-lookbefore" on the command line draws the look as it was before this (the test's before/after from one build).
public static class LookStandard
{
    public static readonly bool Before = System.Environment.CommandLine.Contains("-lookbefore");

    // ---------------------------------------------------------------- screen-space occlusion (URP_Renderer)
    // a contact shadow where things meet, not a dirty halo: 0.9 m of reach darkened a man's face in wedges and drew a
    // grey cloud a metre round every wall foot; in direct sun it is mostly the sun's own shadow's job
    // (owner, 11 Dec 2026, his close-up over the shoulder: soot on the sunlit top of the shoulder, the neck and the carrier's
    //  edges. The occlusion is a contact shadow - 22 cm, not 32 - and lets the sun through: direct 0.07, not 0.12)
    public const float SsaoRadius = 0.22f, SsaoIntensity = 0.90f, SsaoDirect = 0.07f, SsaoFalloff = 100f;
    public const float OldSsaoRadius = 0.9f, OldSsaoIntensity = 1.75f, OldSsaoDirect = 0.45f, OldSsaoFalloff = 120f;

    // ---------------------------------------------------------------- shadows (URP_PC)
    // the first cascade 7 m (it was 9): a finer shadow on a man and the wall beside him; the biases down from 1 / 0.8,
    // which lifted a shadow off its caster (a boot's shadow a hand from the boot) - checked for acne on faces and walls
    public static readonly Vector3 CascadeSplits = new(0.047f, 0.16f, 0.42f), OldCascadeSplits = new(0.06f, 0.18f, 0.45f);
    public const float ShadowDepthBias = 0.7f, ShadowNormalBias = 0.45f, OldShadowDepthBias = 1f, OldShadowNormalBias = 0.8f;

    // ---------------------------------------------------------------- the lens
    public const float BloomThreshold = 1.1f, BloomIntensity = 0.24f, BloomScatter = 0.62f, BloomDirt = 0.8f;
    public const float VignetteIntensity = 0.18f, VignetteSmoothness = 0.45f;
    public const FilmGrainLookup Grain = FilmGrainLookup.Thin1; public const float GrainIntensity = 0.06f, GrainResponse = 0.8f;
    public const float ChromaticAberration = 0f;      // (owner's lighting brief, 15 Dec 2026: the fringe broke the gun's edges in first person - off)

    // ---------------------------------------------------------------- per time of day: DAWN NOON AFTERNOON SUNSET MIDNIGHT
    // the sun's colour as a film-maker gives it: a colour temperature, then a small tint for what the air does to it
    // (sunset first at 2300 K: with the skin's own scatter a face went brick red - 2700 K, the owner's old sunset colour)
    public static readonly float[] SunKelvin = { 3300f, 5500f, 4500f, 2700f, 8500f, 5200f };
    public static readonly Color[] SunTint = { new(1f, 0.97f, 0.97f), Color.white, Color.white, new(1f, 0.93f, 0.86f), new(0.62f, 0.74f, 1f), new(1f, 0.9f, 0.9f) };
    // saturation in all (the old was the preset's less 10: -22 -14 -16 -4 -28, drained to grey at dawn and night)
    public static readonly float[] Saturation = { -12f, -9f, -10f, -8f, -14f, -13f };
    // contrast: ACES has its own; the old 12-16 on top crushed a face's shaded side to black at noon
    public static readonly float[] Contrast = { 9f, 11f, 10f, 9f, 6f, 8f };
    // the cinema split: shade a little cool, light a little warm (URP's split toning: grey is no change)
    public static readonly Color[] SplitShadows = { new(0.47f, 0.5f, 0.56f), new(0.48f, 0.5f, 0.55f), new(0.48f, 0.5f, 0.54f), new(0.45f, 0.49f, 0.58f), new(0.46f, 0.5f, 0.58f), new(0.46f, 0.49f, 0.57f) };
    public static readonly Color[] SplitHighlights = { new(0.55f, 0.51f, 0.48f), new(0.53f, 0.51f, 0.48f), new(0.55f, 0.51f, 0.46f), new(0.53f, 0.5f, 0.47f), new(0.5f, 0.5f, 0.52f), new(0.53f, 0.5f, 0.5f) };   // (sunset 0.58 0.5 0.42 first: the sun already paints it orange)
    // the light on a face in shade, from the sky and the ground (TimeOfDay's ambient x this): the shaded cheek at 0.07-0.1
    // on the screen was below any film's toe
    public static readonly float[] AmbientLift = { 1.08f, 1.05f, 1.05f, 1.05f, 1f, 1.05f };

    public static Color SunColour(int time)
    {
        var c = Mathf.CorrelatedColorTemperatureToRGB(SunKelvin[time]) * SunTint[time];
        float m = Mathf.Max(c.r, Mathf.Max(c.g, c.b)); return m > 0 ? new Color(c.r / m, c.g / m, c.b / m, 1f) : Color.white;
    }

    // ---------------------------------------------------------------- into the pipeline at start
    public static string PipelineInfo = "";
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() => ApplyPipeline();
    public static void ApplyPipeline()
    {
        var info = new System.Text.StringBuilder();
        foreach (var rp in new[] { GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset, QualitySettings.renderPipeline as UniversalRenderPipelineAsset })
        {
            if (!rp || rp.name.Contains("Mobile")) continue;          // the phone's pipeline keeps its own, lighter settings
            rp.cascade4Split = Before ? OldCascadeSplits : CascadeSplits;
            rp.shadowDepthBias = Before ? OldShadowDepthBias : ShadowDepthBias;
            rp.shadowNormalBias = Before ? OldShadowNormalBias : ShadowNormalBias;
            info.Append($"{rp.name}: splits {rp.cascade4Split.x:F3}/{rp.cascade4Split.y:F3}/{rp.cascade4Split.z:F3}, bias {rp.shadowDepthBias}/{rp.shadowNormalBias}; ");
            try
            {
                var list = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(rp) as ScriptableRendererData[];
                if (list != null)
                    foreach (var data in list)
                    {
                        if (!data) continue;
                        foreach (var f in data.rendererFeatures)
                        {
                            if (!f || f.GetType().Name != "ScreenSpaceAmbientOcclusion") continue;
                            var sf = f.GetType().GetField("m_Settings", BindingFlags.NonPublic | BindingFlags.Instance); var s = sf?.GetValue(f); if (s == null) continue;
                            void Set(string n, float v) { var fi = s.GetType().GetField(n, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance); if (fi != null) fi.SetValue(s, v); }
                            Set("Radius", Before ? OldSsaoRadius : SsaoRadius); Set("Intensity", Before ? OldSsaoIntensity : SsaoIntensity);
                            Set("DirectLightingStrength", Before ? OldSsaoDirect : SsaoDirect); Set("Falloff", Before ? OldSsaoFalloff : SsaoFalloff);
                            sf.SetValue(f, s);          // (a struct in some versions: put the changed copy back)
                            float Get(string n) { var fi = s.GetType().GetField(n, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance); return fi != null ? (float)fi.GetValue(s) : -1; }
                            info.Append($"{data.name} SSAO radius {Get("Radius")}, intensity {Get("Intensity")}, direct {Get("DirectLightingStrength")}; ");
                        }
                    }
            }
            catch (System.Exception e) { info.Append("SSAO not reached: " + e.Message + "; "); }
        }
        PipelineInfo = (Before ? "BEFORE: " : "") + info;
    }
}
