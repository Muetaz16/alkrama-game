using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// THE GUN IN THE HANDS, AT EVERY HOUR (owner's lighting brief, 15 Dec 2026: "the weapon must not become a flat black
// silhouette in low dawn light"). The gun and the arms are drawn by their own overlay camera (ViewModel's vmCam) and
// already have their own lights there - a key over the support side, a cool rim from behind, a fill on the arms - tuned
// shot by shot by the owner. This does not add a fourth light: it tells those lights where the sun is.
//   Rim        the rim comes from the sun's side of the gun (above it a little) instead of from a fixed corner, at the
//              profile's share of the key, in the sun's colour: with the sun ahead and low (dawn, sunset), the edges facing
//              the eye - the rails, the bolt carrier, the ribs of the barrel - catch it the way they do in the real light
//   Key floor  with the sun ahead and low the gun is lit from behind: its key is raised by the profile's floor, so the
//              side the eye sees keeps its metal instead of going to one black shape
//   Bias       the gun's overlay camera draws its own shadow map (the gun and the arms shadowing themselves). Its texels
//              are the world's (the same cascades), metres across on a 0.6 m receiver, and the world's bias - 0.7 / 0.45,
//              set fine for the street - draws acne on the receiver's flats. For that camera only, the sun takes its own
//              bias, and takes the world's back when the camera is done.
public static class ViewModelLightingRig
{
    public static bool On { get; private set; }
    public static float Rim = 0.65f, KeyFloor;
    public static Vector3 ToSun = Vector3.up; public static Color SunColour = Color.white; public static float Elevation = 45f;
    public const float GunDepthBias = 1.6f, GunNormalBias = 1.2f;

    static bool hooked; static Light biasLight; static UniversalAdditionalLightData biasData; static bool keepPipeline; static float keepDepth, keepNormal; static bool swapped;

    public static void Set(TimeOfDaySystem s, Color sunCol, Vector3 toSun)
    {
        On = true; Rim = s.S.rim; KeyFloor = s.S.keyFloor; ToSun = toSun; SunColour = sunCol; Elevation = s.S.Elevation;
        if (!hooked) { hooked = true; RenderPipelineManager.beginCameraRendering += Begin; RenderPipelineManager.endCameraRendering += End; }
    }

    /// <summary>Where the rim stands from the gun, given the camera and the gun's own default.</summary>
    public static Vector3 RimDir(Transform cam, Vector3 fallback)
    {
        if (!On) return fallback;
        var d = (ToSun + cam.up * 0.35f).normalized;
        // never from straight behind the eye (it would light the gun flat, a second key): pushed to the far side of the gun
        float back = Vector3.Dot(d, -cam.forward); if (back > 0.3f) d = (d + cam.forward * (back - 0.3f) * 2f).normalized;
        return d;
    }
    /// <summary>How much the key is raised: the sun ahead of the eye and low.</summary>
    public static float KeyBoost(Transform cam)
    {
        if (!On) return 1f;
        float ahead = Mathf.Clamp01(Vector3.Dot(ToSun, cam.forward)), low = 1f - Mathf.Clamp01(Elevation / 30f);
        return 1f + KeyFloor * ahead * low;
    }

    static bool IsGunCamera(Camera c)
    {
        if (!c || c.cameraType != CameraType.Game) return false;
        var d = c.GetUniversalAdditionalCameraData();
        return d && d.renderType == CameraRenderType.Overlay && (c.cullingMask & (1 << ViewModel.GunLayer)) != 0;
    }
    static void Begin(ScriptableRenderContext ctx, Camera c)
    {
        if (!On || !IsGunCamera(c)) return;
        var sun = RenderSettings.sun; if (!sun) return;
        if (biasLight != sun) { biasLight = sun; biasData = sun.GetUniversalAdditionalLightData(); }
        if (!biasData) return;
        keepPipeline = biasData.usePipelineSettings; keepDepth = sun.shadowBias; keepNormal = sun.shadowNormalBias;
        biasData.usePipelineSettings = false; sun.shadowBias = GunDepthBias; sun.shadowNormalBias = GunNormalBias; swapped = true;
    }
    static void End(ScriptableRenderContext ctx, Camera c)
    {
        if (!swapped || !IsGunCamera(c) || !biasLight) return;
        biasData.usePipelineSettings = keepPipeline; biasLight.shadowBias = keepDepth; biasLight.shadowNormalBias = keepNormal; swapped = false;
    }
}
