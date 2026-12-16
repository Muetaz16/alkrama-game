using UnityEngine;
using UnityEngine.Rendering;

// URP Render-Pipeline material helper for "ثمن الكرامة" (Price of Dignity).
// Mirrors HDRP's Rp API so all shared gameplay, weapon, car, FX, and squad scripts compile
// and render natively on Universal Render Pipeline (URP/Lit + Sprites/Default) with zero HDRP dependencies.
public static class Rp
{
    static Shader litShader, fxShader;

    static Shader LitShader => litShader ? litShader : (litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));

    public static Shader Fx => fxShader ? fxShader : (fxShader = Shader.Find("Sprites/Default"));

    // No-op in URP (Sprites/Default is already unaffected by HDRP EV100 exposure)
    public static void FxExposure(float ev100) { }

    public static Material Lit(string name, Color c, float metal = 0f, float smooth = 0.3f, Texture tex = null)
    {
        var m = new Material(LitShader) { name = name };
        m.SetColor("_BaseColor", c);
        m.SetColor("_Color", c);
        m.SetFloat("_Metallic", metal);
        m.SetFloat("_Smoothness", smooth);
        if (!tex && Grimy(name, c)) tex = GunFactory.Grime();
        if (tex) { m.SetTexture("_BaseMap", tex); m.mainTexture = tex; }
        m.enableInstancing = true;
        return m;
    }

    // flat colours get the faint grime (GunFactory.Grime) - not glass, lamps, glows, water or the sky
    static readonly string[] clean = { "glass", "lamp", "glow", "sky", "water", "flash", "tracer", "fire", "light", "lens", "dot", "reticle", "holo", "blood", "indicator" };
    static bool Grimy(string name, Color c)
    {
        if (c.a < 0.99f) return false;
        var n = (name ?? "").ToLowerInvariant();
        foreach (var k in clean) if (n.Contains(k)) return false;
        return true;
    }

    public static Material Pbr(string name, Texture albedo, Texture normal, Texture ms, Color tint, float smoothness, float bump)
    {
        var m = new Material(LitShader) { name = name };
        m.SetColor("_BaseColor", tint);
        if (albedo) { m.SetTexture("_BaseMap", albedo); m.mainTexture = albedo; }
        if (normal) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", bump); m.EnableKeyword("_NORMALMAP"); }
        if (ms) { m.SetTexture("_MetallicGlossMap", ms); m.EnableKeyword("_METALLICSPECGLOSSMAP"); }
        m.SetFloat("_Smoothness", Mathf.Clamp01(smoothness));
        m.enableInstancing = true;
        return m;
    }

    public static Material Cutout(string name, Color c, float metal, float smooth, Texture tex, float cutoff)
    {
        var m = Lit(name, c, metal, smooth, tex);
        m.SetFloat("_AlphaClip", 1f);
        m.SetFloat("_Cutoff", cutoff);
        m.SetFloat("_Cull", 0f);
        m.EnableKeyword("_ALPHATEST_ON");
        m.renderQueue = (int)RenderQueue.AlphaTest;
        return m;
    }

    public static void Color(Material m, Color c)
    {
        if (!m) return;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
    }

    // LIGHT THAT ADDS LIKE LIGHT (owner, 16 Dec 2026: "black patches, a primitive cartoon, not cinema"). The project was in GAMMA
    // colour space: the shader added lights on display values, so a surface turning away from the sun fell off as the 2.2nd power
    // of what light does and went to a black patch. It is LINEAR now. Every strength the owner signed off was set in gamma units;
    // these turn one into the linear strength that leaves the picture as bright as it was where that light falls full on:
    //   Lin    a light on its own (a lamp in the dark), or a colour's value
    //   Over   a light added on the sky's light already there: (sky + i)^2.2 - sky^2.2
    public static bool Linear => QualitySettings.activeColorSpace == ColorSpace.Linear;
    /// <summary>The sky's light now, in gamma units (TimeOfDaySystem).</summary>
    public static float SkyNow = 0.85f;
    public static float Lin(float g) => Linear ? Mathf.Pow(Mathf.Max(g, 0f), 2.2f) : g;
    public static Vector4 Lin(Color c) => Linear ? new Vector4(Lin(c.r), Lin(c.g), Lin(c.b), c.a) : (Vector4)c;
    /// <summary>share: how much of the light's intensity arrives where it is meant to (1 / distance squared for a lamp).</summary>
    public static float Over(float i, float share = 1f) => Linear ? (Lin(SkyNow + i * share) - Lin(SkyNow)) / Mathf.Max(share, 1e-4f) : i;

    // Light and glow strengths. The shared scripts carry HDRP numbers (lumens, colours for HDRP's exposure);
    // on URP those blow the whole picture out to white. Each place gives both, and this pipeline takes its own.
    public static float Light(float hdrp, float urp) => urp;
    public static Color Glow(Color hdrp, Color urp) => urp;

    public static bool DecalsReady => false;
    public static Material Decal(string name, Texture tex, Color tint, float smoothness = 0.1f) => null;
}
