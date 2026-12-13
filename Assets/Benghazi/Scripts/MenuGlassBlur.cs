using UnityEngine;

// Real-Time GPU Dual-Kawase Frosted Glass Backdrop Blur (Phase 5).
// Blurs the active MenuBackdrop painting (including smooth crossfade blending) into a lightweight
// 512x288 RenderTexture on the GPU. UiKit.DrawGlassPanel samples the exact screen-space UV slice
// of this blurred texture behind every card for authentic AAA PS5/CoD glassmorphism.
public static class MenuGlassBlur
{
    static Material blurMat;
    static RenderTexture rtA, rtB;
    static bool triedShader;
    static Texture2D lastCur, lastPrev;
    static float lastBlend = -1f;

    /// <summary>True when the GPU Kawase frosted backdrop texture is ready to sample.</summary>
    public static bool Ready => rtA != null && blurMat != null;

    /// <summary>The live GPU-blurred backdrop texture in screen space.</summary>
    public static RenderTexture BlurredTexture => rtA;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        if (rtA) rtA.Release();
        if (rtB) rtB.Release();
        rtA = rtB = null;
        blurMat = null;
        triedShader = false;
        lastCur = lastPrev = null;
        lastBlend = -1f;
    }

    static bool Ensure()
    {
        if (blurMat && rtA && rtB) return true;
        if (triedShader && !blurMat) return false;
        triedShader = true;
        var sh = Resources.Load<Shader>("Look/MenuKawaseBlur");
        if (!sh || !sh.isSupported) return false;
        blurMat = new Material(sh) { name = "Menu Kawase Blur" };
        rtA = new RenderTexture(512, 288, 0, RenderTextureFormat.ARGB32) { name = "MenuBlurA", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        rtB = new RenderTexture(512, 288, 0, RenderTextureFormat.ARGB32) { name = "MenuBlurB", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        return true;
    }

    /// <summary>Updates the GPU Kawase blur texture when the active backdrop or crossfade changes.</summary>
    public static void UpdateFromBackdrop(Texture2D cur, Texture2D prev, float blend01)
    {
        if (!cur || !Ensure()) return;
        float qBlend = Mathf.Round(blend01 * 24f) / 24f;
        if (cur == lastCur && prev == lastPrev && Mathf.Approximately(qBlend, lastBlend)) return;
        lastCur = cur; lastPrev = prev; lastBlend = qBlend;

        var active = RenderTexture.active;
        blurMat.SetTexture("_PrevTex", prev ? prev : cur);
        blurMat.SetFloat("_Blend", prev ? blend01 : 1f);
        blurMat.SetFloat("_Offset", 1.5f);
        Graphics.Blit(cur, rtA, blurMat, 0);

        // Two additional wide Kawase passes -> silky frosted glass refraction
        blurMat.SetFloat("_Offset", 2.8f);
        Graphics.Blit(rtA, rtB, blurMat, 1);
        blurMat.SetFloat("_Offset", 4.5f);
        Graphics.Blit(rtB, rtA, blurMat, 1);
        RenderTexture.active = active;
    }

    /// <summary>Draws the screen-aligned GPU-blurred glass slice inside r before UiKit tints it.</summary>
    public static void DrawFrostedSlice(Rect r, float strength)
    {
        if (!Ready || strength <= 0.01f) return;
        float sw = Mathf.Max(1f, Screen.width), sh = Mathf.Max(1f, Screen.height);
        float u0 = Mathf.Clamp01(r.x / sw);
        float uw = Mathf.Clamp01(r.width / sw);
        // IMGUI y is top-down; RenderTexture UV v is bottom-up
        float v0 = Mathf.Clamp01(1f - r.yMax / sh);
        float vh = Mathf.Clamp01(r.height / sh);
        var prev = GUI.color;
        GUI.color = new Color(0.86f, 0.88f, 0.92f, Mathf.Clamp01(strength));
        GUI.DrawTextureWithTexCoords(r, rtA, new Rect(u0, v0, uw, vh), true);
        GUI.color = prev;
    }
}
