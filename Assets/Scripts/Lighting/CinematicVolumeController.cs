using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// THE PICTURE'S GRADE, FROM THE CLOCK (owner's lighting brief, 15 Dec 2026). One global volume at priority 40.5: over
// TimeOfDay's own (40, which keeps the lens - bloom, vignette, grain, fringe - and the quality menu's scaling of it),
// under the night-vision tube (41), which must still be able to take the colour away. Everything on it comes from the
// blended profiles, set each frame by TimeOfDaySystem:
//   Tonemapping   ACES (the filmic curve; URP 17.6 gives no parameters on it - the "black shoulder" is held by the lift
//                 offset below, which keeps the deepest shade off pure black)
//   Exposure      the profile's post-exposure (stops on everything, so the game's fires and lamps, which are not
//                 pre-exposed, keep the owner's balance) + TimeOfDay's eye (the indoor adaptation), clamped so the
//                 camera never opens past the profile's EV minimum. The physical exposure itself is in the lights
//                 (TimeOfDaySystem.Rendered): URP has no auto-exposure, and pre-exposing is what HDRP does inside.
//   Lift/Gamma/Gain  the brief's hexes taken as the HUE of each trackball (URP's lift/gamma/gain read only the chroma of
//                 a colour: the hex as given, #13161C, is so dark its chroma is near nothing), scaled by gradeStrength
//   Contrast, saturation, split toning: as the profile says (no saturated filter: saturation stays below 0)
//   White balance, shadows/midtones/highlights, the bloom's tint: the scene's PostFX asset under all of this had +5 white
//                 balance, its highlights tinted 1.07/1/0.90 and a warm bloom, at every hour - with the low suns it was
//                 the "Mars" the owner saw. Here the white balance is the profile's, the three ranges neutral, the bloom's
//                 tint the profile's.
public class CinematicVolumeController : MonoBehaviour
{
    public static CinematicVolumeController Instance { get; private set; }
    Volume vol; Tonemapping tone; ColorAdjustments ca; LiftGammaGain lgg; SplitToning split; WhiteBalance wbal; Bloom bloom; ShadowsMidtonesHighlights smh; DepthOfField dof;
    Texture dirtTex;
    public float PostExposure { get; private set; }

    public static CinematicVolumeController Ensure(Transform parent)
    {
        if (Instance) return Instance;
        var go = new GameObject("Cinematic volume"); go.transform.SetParent(parent, false);
        return Instance = go.AddComponent<CinematicVolumeController>();
    }

    void Awake()
    {
        Instance = this;
        vol = gameObject.AddComponent<Volume>(); vol.isGlobal = true; vol.priority = 40.5f;
        var prof = ScriptableObject.CreateInstance<VolumeProfile>(); prof.name = "Cinematic (time of day)";
        tone = prof.Add<Tonemapping>(true); tone.mode.Override(TonemappingMode.ACES);
        ca = prof.Add<ColorAdjustments>(true);
        ca.postExposure.overrideState = true; ca.contrast.overrideState = true; ca.saturation.overrideState = true; ca.colorFilter.Override(Color.white);
        lgg = prof.Add<LiftGammaGain>(true); lgg.lift.overrideState = true; lgg.gamma.overrideState = true; lgg.gain.overrideState = true;
        split = prof.Add<SplitToning>(true); split.shadows.overrideState = true; split.highlights.overrideState = true; split.balance.Override(0f);
        wbal = prof.Add<WhiteBalance>(true); wbal.temperature.overrideState = true; wbal.tint.overrideState = true;
        smh = prof.Add<ShadowsMidtonesHighlights>(true); smh.shadows.Override(new Vector4(1f, 1f, 1f, 0f)); smh.midtones.Override(new Vector4(1f, 1f, 1f, 0f)); smh.highlights.Override(new Vector4(1f, 1f, 1f, 0f));
        // the bloom from the profile (the owner's third brief: 0.15 over 0.95, a lens dirt), still scaled and switched by the
        // quality menu's lens tier as the lens volume under it is
        bloom = prof.Add<Bloom>(true); bloom.tint.overrideState = true; bloom.intensity.overrideState = true; bloom.threshold.overrideState = true;
        dirtTex = Resources.Load<Texture2D>("Lighting/Detail/lens_dirt");
        if (dirtTex) { bloom.dirtTexture.Override(dirtTex); bloom.dirtIntensity.overrideState = true; }
        // depth of field, physical (aperture, focal length) - on only where a profile asks (none does: see TimeOfDayProfile.depthOfField)
        dof = prof.Add<DepthOfField>(true); dof.mode.Override(DepthOfFieldMode.Off); dof.focusDistance.overrideState = true; dof.aperture.overrideState = true; dof.focalLength.overrideState = true;
        vol.profile = prof;
    }
    void OnDestroy() { if (Instance == this) Instance = null; }

    public void Set(TimeOfDaySystem s)
    {
        var S = s.S;
        // the eye opens no further than the lens can: the profile's EV minimum
        float eye = Mathf.Min(TimeOfDay.EyeStops, Mathf.Max(0f, s.EvNow - S.evMin));
        PostExposure = S.postExposure + eye;
        ca.postExposure.value = PostExposure;
        ca.contrast.value = S.contrast; ca.saturation.value = Mathf.Min(S.saturation, 0f);
        lgg.lift.value = Trackball(S.lift, S.gradeStrength, S.liftOff);
        lgg.gamma.value = Trackball(S.gamma, S.gradeStrength, S.gammaOff);
        lgg.gain.value = Trackball(S.gain, S.gradeStrength, S.gainOff);
        var mid = new Color(0.5f, 0.5f, 0.5f); split.shadows.value = Color.LerpUnclamped(mid, S.splitS, TimeOfDaySystem.SplitShare); split.highlights.value = Color.LerpUnclamped(mid, S.splitH, TimeOfDaySystem.SplitShare);
        wbal.temperature.value = S.wb; wbal.tint.value = S.wbTint; bloom.tint.value = S.bloomTint;
        // the deep shade a cool slate (#131720), never brown: only its hue, toward it by the profile's strength
        var st = Color.Lerp(Color.white, TimeOfDayProfile.Normalised(S.shadowsTint), Mathf.Clamp01(S.shadowsK));
        smh.shadows.value = new Vector4(st.r, st.g, st.b, 0f);
        int tier = GraphicsQuality.PostFxTier; float mul = tier switch { 0 => 0f, 1 => 0.65f, 2 => 1f, _ => 1.15f };
        bloom.active = true; bloom.intensity.value = S.bloomI * mul;      // (on at every tier, zero at the lowest: off, the scene PostFX's bloom 0.34 over 0.95 came through)
        bloom.threshold.value = S.bloomT;      // (it stood behind the comment above until 16 Dec 2026: never set)
        if (dirtTex) bloom.dirtIntensity.value = S.dirt;
        bool d = S.dof > 0.5f; dof.mode.value = d ? DepthOfFieldMode.Bokeh : DepthOfFieldMode.Off;
        if (d) { dof.focusDistance.value = S.focus; dof.aperture.value = S.aperture; dof.focalLength.value = S.focal; }
    }
    public static Vector4 Trackball(Color hex, float strength, float offset)
    {
        var c = Color.Lerp(Color.white, TimeOfDayProfile.Normalised(hex), Mathf.Clamp01(strength));
        return new Vector4(c.r, c.g, c.b, offset);
    }
    public string Line() => $"grade: post {PostExposure:+0.00;-0.00} contrast {ca.contrast.value:F0} sat {ca.saturation.value:F0} lift {lgg.lift.value} gamma {lgg.gamma.value} gain {lgg.gain.value} wb {wbal.temperature.value:F1} shadows {smh.shadows.value} bloom {bloom.intensity.value:F2}/{bloom.threshold.value:F2} dirt {(dirtTex ? bloom.dirtIntensity.value : 0f):F2} dof {dof.mode.value} tonemap {tone.mode.value}";
}
