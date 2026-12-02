using System.Collections.Generic;
using UnityEngine;

// Unified AAA Military UI Design System for Price of Dignity / ثمن الكرامة (Arabic RTL + English LTR).
// Provides consistent modern typography (Dubai / Tahoma for Arabic, Bahnschrift / Segoe UI for English),
// frosted obsidian-glass panels with top specular edges, L-shaped tactical corner brackets,
// directional vignette backdrops, tapered gold dividers, and 2x2 supersampled vector icons.
public static class UiKit
{
    public static readonly Color Gold = new(0.91f, 0.77f, 0.44f, 1f);
    public static readonly Color GoldSoft = new(0.91f, 0.77f, 0.44f, 0.55f);
    public static readonly Color Obsidian = new(0.055f, 0.070f, 0.092f, 0.86f);
    public static readonly Color ObsidianDeep = new(0.032f, 0.042f, 0.056f, 0.92f);
    public static readonly Color HoverFill = new(0.16f, 0.145f, 0.105f, 0.95f);
    public static readonly Color ActiveFill = new(0.22f, 0.185f, 0.112f, 0.97f);
    public static readonly Color BorderDim = new(0.85f, 0.88f, 0.92f, 0.16f);
    public static readonly Color Crimson = new(0.76f, 0.16f, 0.12f, 0.96f);
    public static readonly Color CrimsonHover = new(0.88f, 0.21f, 0.16f, 0.99f);
    public static readonly Color Emerald = new(0.26f, 0.88f, 0.46f, 1f);
    public static readonly Color TextMain = new(0.96f, 0.97f, 0.98f, 1f);
    public static readonly Color TextMuted = new(0.71f, 0.75f, 0.80f, 1f);

    public static Font ArFont { get; private set; }
    public static Font EnFont { get; private set; }
    public static Font ActiveFont => Loc.IsArabic ? ArFont : EnFont;

    // Shared styles (auto-rebuilt when screen height or language changes)
    public static GUIStyle StHero, StHeroAr, StHeroEn, StTitle, StSection, StBtn, StBtnLead, StSub, StSubLead,
        StBodyRight, StBodyLeft, StSmall, StSmallLead, StMicroCenter, StHudTitle, StHudMed, StHudSmall, StHudCenter, StAmmoBig, StAmmoSub;

    // Procedural anti-aliased UI textures & icons
    public static Texture2D TexVignette, TexGradV, TexGradH, TexGradFadeBoth, TexChevron;
    public static Texture2D IcStory, IcMulti, IcOptions, IcGlobe, IcSquad, IcRadio;

    static int styledH;
    static Loc.Lang styledLang;
    static bool builtTextures;
    static readonly Dictionary<string, string> shapedCache = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        ArFont = EnFont = null;
        styledH = 0; builtTextures = false;
        shapedCache.Clear();
    }

    public static string ShapeAr(string ar)
    {
        if (string.IsNullOrEmpty(ar)) return "";
        if (!shapedCache.TryGetValue(ar, out var v)) { v = ArabicText.Shape(ar); shapedCache[ar] = v; }
        return v;
    }

    public static string ShapeIfArabic(string s) => Loc.IsArabic ? ShapeAr(s) : (s ?? "");
    public static string Tx(string ar, string en) => Loc.IsArabic ? ShapeAr(ar) : en;

    public static void Ensure(float screenH)
    {
        // Tahoma guarantees 100% defect-free Arabic Presentation Forms kerning in Unity IMGUI;
        // Bahnschrift delivers razor-sharp Call of Duty military condensed typography for English!
        if (!ArFont) ArFont = Font.CreateDynamicFontFromOSFont(new[] { "Tahoma", "Arial" }, 48);
        if (!EnFont) EnFont = Font.CreateDynamicFontFromOSFont(new[] { "Bahnschrift", "Segoe UI Semibold", "Arial" }, 48);
        if (!builtTextures) BuildTextures();

        int key = Mathf.RoundToInt(screenH);
        if (StHero != null && styledH == key && styledLang == Loc.Current) return;
        styledH = key; styledLang = Loc.Current;

        var f = ActiveFont;
        var lb = GUI.skin.label;
        var lead = Loc.IsArabic ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
        // Arabic Dubai/Tahoma has slightly taller ascenders than condensed Bahnschrift; calibrate scale harmoniously
        float k = Loc.IsArabic ? 0.96f : 1.0f;

        StHero = new GUIStyle(lb) { font = f, fontSize = Mathf.RoundToInt(screenH * 0.064f * k), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false };
        StHeroAr = new GUIStyle(lb) { font = ArFont, fontSize = Mathf.RoundToInt(screenH * 0.068f), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false };
        StHeroEn = new GUIStyle(lb) { font = EnFont, fontSize = Mathf.RoundToInt(screenH * 0.038f), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false };
        StTitle = new GUIStyle(lb) { font = f, fontSize = Mathf.RoundToInt(screenH * 0.036f * k), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false };
        StSection = new GUIStyle(lb) { font = f, fontSize = Mathf.RoundToInt(screenH * 0.022f * k), fontStyle = FontStyle.Bold, alignment = lead, wordWrap = false };
        StBtn = new GUIStyle(lb) { font = f, fontSize = Mathf.RoundToInt(screenH * 0.026f * k), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false };
        StBtnLead = new GUIStyle(StBtn) { alignment = lead };
        StSub = new GUIStyle(lb) { font = f, fontSize = Mathf.RoundToInt(screenH * 0.0195f * k), alignment = TextAnchor.MiddleCenter, wordWrap = true };
        StSubLead = new GUIStyle(lb) { font = f, fontSize = Mathf.RoundToInt(screenH * 0.0185f * k), alignment = lead, wordWrap = false };
        StBodyRight = new GUIStyle(lb) { font = f, fontSize = Mathf.RoundToInt(screenH * 0.0205f * k), alignment = TextAnchor.MiddleRight, wordWrap = false };
        StBodyLeft = new GUIStyle(lb) { font = f, fontSize = Mathf.RoundToInt(screenH * 0.0205f * k), alignment = TextAnchor.MiddleLeft, wordWrap = false };
        StSmall = new GUIStyle(lb) { font = f, fontSize = Mathf.RoundToInt(screenH * 0.0175f * k), alignment = TextAnchor.MiddleCenter, wordWrap = false };
        StSmallLead = new GUIStyle(StSmall) { alignment = lead };
        StMicroCenter = new GUIStyle(lb) { font = f, fontSize = Mathf.RoundToInt(screenH * 0.016f * k), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false };

        // Live HUD styles
        StHudTitle = new GUIStyle(lb) { font = f, fontSize = Mathf.RoundToInt(screenH * 0.031f * k), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false };
        StHudMed = new GUIStyle(lb) { font = f, fontSize = Mathf.RoundToInt(screenH * 0.019f * k), fontStyle = FontStyle.Bold, alignment = lead, wordWrap = false };
        StHudSmall = new GUIStyle(lb) { font = f, fontSize = Mathf.RoundToInt(screenH * 0.0165f * k), alignment = lead, wordWrap = false };
        StHudCenter = new GUIStyle(lb) { font = f, fontSize = Mathf.RoundToInt(screenH * 0.0165f * k), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = false };
        StAmmoBig = new GUIStyle(lb) { font = EnFont, fontSize = Mathf.RoundToInt(screenH * 0.044f), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight, wordWrap = false };
        StAmmoSub = new GUIStyle(lb) { font = EnFont, fontSize = Mathf.RoundToInt(screenH * 0.022f), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, wordWrap = false };
    }

    // ---- AAA Drawing Primitives ----

    public static void DrawMenuBackdrop(float w, float h, bool showcaseSide = false)
    {
        // Soft cinematic dark tint + vignette so the live HDRP Corniche seafront still breathes behind the glass
        GUI.color = new Color(0.018f, 0.024f, 0.034f, showcaseSide ? 0.56f : 0.78f);
        GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture);
        if (showcaseSide && TexGradH)
        {
            // Darker behind the active menu column (right for Arabic RTL, left for English LTR)
            GUI.color = new Color(0.012f, 0.016f, 0.024f, 0.88f);
            if (Loc.IsArabic) GUI.DrawTextureWithTexCoords(new Rect(w * 0.35f, 0, w * 0.65f, h), TexGradH, new Rect(1, 0, -1, 1));
            else GUI.DrawTexture(new Rect(0, 0, w * 0.65f, h), TexGradH);
        }
        if (TexVignette)
        {
            GUI.color = new Color(0.01f, 0.012f, 0.018f, 0.82f);
            GUI.DrawTexture(new Rect(0, 0, w, h), TexVignette);
        }
        // Subtle top & bottom cinema hairlines
        GUI.color = new Color(Gold.r, Gold.g, Gold.b, 0.28f);
        GUI.DrawTexture(new Rect(0, 0, w, 2f), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(0, h - 2f, w, 2f), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    public static void DrawGlassPanel(Rect r, Color fill, Color border, Color? leadingAccent = null, bool brackets = false, float borderThick = 1f)
    {
        var w = Texture2D.whiteTexture;
        // Frosted dark gradient body
        GUI.color = fill;
        GUI.DrawTexture(r, TexGradV ? TexGradV : w);
        // 1px specular glass top edge
        GUI.color = new Color(1f, 1f, 1f, 0.09f);
        GUI.DrawTexture(new Rect(r.x + 1f, r.y + 1f, r.width - 2f, 1f), w);
        // Outer border
        GUI.color = border;
        DrawBorder(r, borderThick);
        // Leading edge accent bar (Right for Arabic RTL, Left for English LTR)
        if (leadingAccent.HasValue)
        {
            GUI.color = leadingAccent.Value;
            float bx = Loc.IsArabic ? r.xMax - 4f : r.x;
            GUI.DrawTexture(new Rect(bx, r.y, 4f, r.height), w);
        }
        if (brackets) DrawBrackets(r, Gold, 10f, 2f);
        GUI.color = Color.white;
    }

    public static void DrawBorder(Rect r, float t)
    {
        var w = Texture2D.whiteTexture;
        GUI.DrawTexture(new Rect(r.x, r.y, r.width, t), w);
        GUI.DrawTexture(new Rect(r.x, r.yMax - t, r.width, t), w);
        GUI.DrawTexture(new Rect(r.x, r.y, t, r.height), w);
        GUI.DrawTexture(new Rect(r.xMax - t, r.y, t, r.height), w);
    }

    public static void DrawBrackets(Rect r, Color c, float len = 10f, float t = 2f)
    {
        var w = Texture2D.whiteTexture;
        GUI.color = c;
        // Top-Left
        GUI.DrawTexture(new Rect(r.x, r.y, len, t), w); GUI.DrawTexture(new Rect(r.x, r.y, t, len), w);
        // Top-Right
        GUI.DrawTexture(new Rect(r.xMax - len, r.y, len, t), w); GUI.DrawTexture(new Rect(r.xMax - t, r.y, t, len), w);
        // Bottom-Left
        GUI.DrawTexture(new Rect(r.x, r.yMax - t, len, t), w); GUI.DrawTexture(new Rect(r.x, r.yMax - len, t, len), w);
        // Bottom-Right
        GUI.DrawTexture(new Rect(r.xMax - len, r.yMax - t, len, t), w); GUI.DrawTexture(new Rect(r.xMax - t, r.yMax - len, t, len), w);
    }

    public static void DrawGoldDivider(float x, float y, float width)
    {
        if (TexGradFadeBoth)
        {
            GUI.color = new Color(Gold.r, Gold.g, Gold.b, 0.85f);
            GUI.DrawTexture(new Rect(x, y, width, 2f), TexGradFadeBoth);
        }
        // Center diamond emblem
        float cx = x + width * 0.5f;
        var prev = GUI.matrix;
        GUIUtility.RotateAroundPivot(45f, new Vector2(cx, y + 1f));
        GUI.color = Gold;
        GUI.DrawTexture(new Rect(cx - 4f, y - 3f, 8f, 8f), Texture2D.whiteTexture);
        GUI.matrix = prev;
        GUI.color = Color.white;
    }

    public static void LabelShadow(Rect r, string text, GUIStyle style, Color c, float offset = 1.5f)
    {
        GUI.color = new Color(0f, 0f, 0f, 0.86f);
        GUI.Label(new Rect(r.x + offset, r.y + offset, r.width, r.height), text, style);
        GUI.color = c;
        GUI.Label(r, text, style);
        GUI.color = Color.white;
    }

    // ---- Procedural Anti-Aliased Textures & Vector Icons ----

    static void BuildTextures()
    {
        builtTextures = true;
        // 1. Cinematic radial vignette
        TexVignette = new Texture2D(128, 128, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < 128; y++) for (int x = 0; x < 128; x++)
        {
            float dx = (x + 0.5f) / 64f - 1f, dy = (y + 0.5f) / 64f - 1f;
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float a = Mathf.Clamp01((r - 0.52f) / 0.88f);
            TexVignette.SetPixel(x, y, new Color(1, 1, 1, a * a));
        }
        TexVignette.Apply();

        // 2. Subtle vertical glass sheen gradient (slightly brighter at top, deeper at bottom)
        TexGradV = new Texture2D(2, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < 64; y++)
        {
            float v = y / 63f; // 0 bottom .. 1 top
            float lum = Mathf.Lerp(0.76f, 1.16f, v);
            var c = new Color(lum, lum, lum, Mathf.Lerp(0.95f, 1f, v));
            TexGradV.SetPixel(0, y, c); TexGradV.SetPixel(1, y, c);
        }
        TexGradV.Apply();

        // 3. Horizontal fade (1 on left -> 0 on right)
        TexGradH = new Texture2D(64, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int x = 0; x < 64; x++)
        {
            float u = x / 63f;
            float a = Mathf.Pow(1f - u, 1.45f);
            var c = new Color(1, 1, 1, a);
            TexGradH.SetPixel(x, 0, c); TexGradH.SetPixel(x, 1, c);
        }
        TexGradH.Apply();

        // 4. Tapered both-ends fade (for compass bar & golden dividers)
        TexGradFadeBoth = new Texture2D(64, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int x = 0; x < 64; x++)
        {
            float u = Mathf.Abs((x / 63f) * 2f - 1f);
            float a = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.45f, 1f, u));
            var c = new Color(1, 1, 1, a);
            TexGradFadeBoth.SetPixel(x, 0, c); TexGradFadeBoth.SetPixel(x, 1, c);
        }
        TexGradFadeBoth.Apply();

        // 5. Call of Duty directional threat chevron
        TexChevron = new Texture2D(128, 48, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var cpx = new Color[128 * 48];
        for (int y = 0; y < 48; y++) for (int x = 0; x < 128; x++)
        {
            float u = (x + 0.5f) / 128f * 2f - 1f, v = (y + 0.5f) / 48f;
            float arch = 0.84f - 0.60f * u * u;
            float thick = Mathf.Lerp(0.24f, 0.04f, Mathf.Abs(u));
            float a = Mathf.Clamp01((1f - Mathf.Abs(v - arch) / thick) * 2.2f) * Mathf.Clamp01((1f - Mathf.Abs(u)) * 3.4f);
            cpx[y * 128 + x] = new Color(1, 1, 1, a);
        }
        TexChevron.SetPixels(cpx); TexChevron.Apply();

        // 6. Crisp 2x2-supersampled tactical icons
        IcStory = MakeIcon(64, (u, v) =>
        {
            float dx = u - 0.5f, dy = v - 0.5f;
            float shield = Mathf.Max(Mathf.Abs(dx) / Mathf.Lerp(0.37f, 0.10f, Mathf.Clamp01((0.36f - v) * 2.3f)), Mathf.Abs(dy) / 0.43f);
            bool rim = shield < 1.0f && shield > 0.83f && v > 0.07f && v < 0.91f;
            float ang = Mathf.Atan2(dy, dx), rad = Mathf.Sqrt(dx * dx + dy * dy);
            bool star = rad < (0.16f + 0.085f * Mathf.Cos(ang * 5f + Mathf.PI * 0.5f));
            return (rim || star) ? 1f : 0f;
        });
        IcMulti = MakeIcon(64, (u, v) =>
        {
            bool Op(float cx, float cy, float s)
            {
                float head = Vector2.Distance(new Vector2(u, v), new Vector2(cx, cy + 0.16f * s));
                float bx = (u - cx) / (0.16f * s), by = (v - (cy - 0.12f * s)) / (0.18f * s);
                return head < 0.095f * s || (bx * bx + by * by < 1f && v > cy - 0.25f * s);
            }
            return (Op(0.5f, 0.50f, 1.15f) || Op(0.21f, 0.43f, 0.82f) || Op(0.79f, 0.43f, 0.82f)) ? 1f : 0f;
        });
        IcOptions = MakeIcon(64, (u, v) =>
        {
            float dx = u - 0.5f, dy = v - 0.5f, r = Mathf.Sqrt(dx * dx + dy * dy), a = Mathf.Atan2(dy, dx);
            float tooth = 0.34f + 0.075f * Mathf.Clamp(Mathf.Cos(a * 8f) * 3f, -1f, 1f);
            return (r < tooth && r > 0.15f) ? 1f : 0f;
        });
        IcGlobe = MakeIcon(64, (u, v) =>
        {
            float dx = u - 0.5f, dy = v - 0.5f, r = Mathf.Sqrt(dx * dx + dy * dy);
            if (r > 0.42f) return 0f;
            bool ring = r > 0.35f;
            bool eq = Mathf.Abs(dy) < 0.03f || Mathf.Abs(Mathf.Abs(dy) - 0.19f) < 0.025f;
            bool mer = Mathf.Abs(dx) < 0.03f || Mathf.Abs(Mathf.Abs(dx) - Mathf.Sqrt(Mathf.Max(0f, 0.17f - dy * dy)) * 0.55f) < 0.028f;
            return (ring || eq || mer) ? 1f : 0f;
        });
        IcRadio = MakeIcon(64, (u, v) =>
        {
            float dx = u - 0.5f, dy = v - 0.45f, r = Mathf.Sqrt(dx * dx + dy * dy);
            bool dot = r < 0.09f;
            bool wave1 = Mathf.Abs(r - 0.22f) < 0.035f && Mathf.Abs(dx) > 0.08f;
            bool wave2 = Mathf.Abs(r - 0.36f) < 0.035f && Mathf.Abs(dx) > 0.14f;
            return (dot || wave1 || wave2) ? 1f : 0f;
        });
        IcSquad = IcMulti;
    }

    static Texture2D MakeIcon(int n, System.Func<float, float, float> fn)
    {
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
        var px = new Color[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float a = 0.25f * (fn((x + 0.25f) / n, (y + 0.25f) / n) + fn((x + 0.75f) / n, (y + 0.25f) / n)
                             + fn((x + 0.25f) / n, (y + 0.75f) / n) + fn((x + 0.75f) / n, (y + 0.75f) / n));
            px[y * n + x] = new Color(1, 1, 1, a);
        }
        t.SetPixels(px); t.Apply(); return t;
    }
}
