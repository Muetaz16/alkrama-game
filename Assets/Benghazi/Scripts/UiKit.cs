using System.Collections.Generic;
using UnityEngine;

// The interface design system of Price of Dignity / ثمن الكرامة (Arabic right-to-left, English left-to-right).
//
// Type: IBM Plex Sans Arabic (Medium for running text, Bold for titles; SIL Open Font License, shipped in
// Assets/Resources/Fonts) for Arabic, Bahnschrift for English. One scale of sizes, all a fraction of the screen
// height, used by every menu and by the HUD - nothing sets a size of its own.
// Surfaces: dark glass cards with rounded corners, a hairline border, a soft shadow under them and a slim accent bar
// on the leading edge (right in Arabic). What is selected or under the pointer gets a gold border and a soft glow.
public static class UiKit
{
    public static readonly Color Gold = new(0.91f, 0.77f, 0.44f, 1f);
    public static readonly Color GoldSoft = new(0.91f, 0.77f, 0.44f, 0.55f);
    public static readonly Color Obsidian = new(0.038f, 0.046f, 0.058f, 0.62f);       // refined translucent military glass, artwork breathing clearly behind
    public static readonly Color ObsidianDeep = new(0.020f, 0.025f, 0.033f, 0.72f);
    public static readonly Color HoverFill = new(0.16f, 0.145f, 0.105f, 0.95f);
    public static readonly Color ActiveFill = new(0.22f, 0.185f, 0.112f, 0.97f);
    public static readonly Color BorderDim = new(0.85f, 0.88f, 0.92f, 0.16f);
    public static readonly Color Crimson = new(0.76f, 0.16f, 0.12f, 0.96f);
    public static readonly Color CrimsonHover = new(0.88f, 0.21f, 0.16f, 0.99f);
    public static readonly Color Emerald = new(0.26f, 0.88f, 0.46f, 1f);
    public static readonly Color TextMain = new(0.96f, 0.97f, 0.98f, 1f);
    public static readonly Color TextMuted = new(0.71f, 0.75f, 0.80f, 1f);

    public static Font ArFont { get; private set; }
    public static Font ArFontBold { get; private set; }
    public static Font EnFont { get; private set; }
    public static Font ActiveFont => Loc.IsArabic ? ArFont : EnFont;

    // Shared styles (auto-rebuilt when screen height or language changes)
    public static GUIStyle StHero, StHeroAr, StHeroEn, StTitle, StSection, StBtn, StBtnLead, StSub, StSubLead,
        StBodyRight, StBodyLeft, StBodyLead, StSmall, StSmallLead, StSmallWrap, StMicroCenter, StMicroLead, StCardTitle, StTag, StBtnSmall, StCta, StHudTitle, StHudMed, StHudSmall, StHudCenter, StAmmoBig, StAmmoSub;

    // Procedural anti-aliased UI textures & icons
    public static Texture2D TexVignette, TexGradV, TexGradH, TexGradFadeBoth, TexChevron, TexSheen, TexFrost, TexFlare;
    public static Texture2D IcStory, IcMulti, IcOptions, IcGlobe, IcSquad, IcRadio, IcPower;

    static int styledH;
    static Loc.Lang styledLang;
    static bool builtTextures;
    static readonly Dictionary<string, string> shapedCache = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        ArFont = ArFontBold = EnFont = null;
        styledH = 0; builtTextures = false;
        shapedCache.Clear(); hoverT.Clear(); hoverWas.Clear(); hoverAt.Clear();
    }

    public static string ShapeAr(string ar)
    {
        if (string.IsNullOrEmpty(ar)) return "";
        // already shaped (its letters in their presentation forms, the line turned round): shaping it again turns it
        // back and leaves the letters unjoined - the SVD's name in the armoury read "SVD فونوغارد ةصانق"
        if (Shaped(ar)) return ar;
        if (!shapedCache.TryGetValue(ar, out var v)) { v = ArabicText.Shape(ar); shapedCache[ar] = v; }
        return v;
    }

    /// <summary>Has this string been through ArabicText.Shape already (presentation forms and no plain letters)?</summary>
    public static bool Shaped(string s)
    {
        bool forms = false;
        foreach (char c in s)
        {
            if (c >= 'ء' && c <= 'ي') return false;
            if ((c >= 'ﹰ' && c <= 'ﻼ') || (c >= 'ﭐ' && c <= '﷿')) forms = true;
        }
        return forms;
    }

    public static string ShapeIfArabic(string s) => Loc.IsArabic ? ShapeAr(s) : (s ?? "");
    /// <summary>A name the player typed, in whatever language the menu is: joined and turned round if it holds Arabic letters,
    /// as it is if not (the raw string is what is kept and edited - CharacterRoster.PlayerName).</summary>
    public static string ShapeAny(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        foreach (char c in s) if (c >= '\u0600' && c <= '\u06FF') return ShapeAr(s);
        return s;
    }
    public static bool HasArabic(string s) { if (s != null) foreach (char c in s) if (c >= '\u0600' && c <= '\u06FF') return true; return false; }
    public static string Tx(string ar, string en) => Loc.IsArabic ? ShapeAr(ar) : en;

    public static void Ensure(float screenH)
    {
        // The Arabic face must carry the presentation forms (U+FE80..) that ArabicText.Shape writes: IBM Plex Sans
        // Arabic has all of them. If the font files are missing, Tahoma (which also has them) stands in.
        if (!ArFont) ArFont = Resources.Load<Font>("Fonts/KaramaSansArabic-Medium");
        if (!ArFontBold) ArFontBold = Resources.Load<Font>("Fonts/KaramaSansArabic-Bold");
        if (!ArFont) ArFont = Font.CreateDynamicFontFromOSFont(new[] { "Tahoma", "Arial" }, 48);
        if (!ArFontBold) ArFontBold = ArFont;
        if (!EnFont) EnFont = Font.CreateDynamicFontFromOSFont(new[] { "Bahnschrift", "Segoe UI Semibold", "Arial" }, 48);
        if (!builtTextures) BuildTextures();
        // every label that does not name a font of its own (the few drawn outside this kit) gets the same face
        if (GUI.skin.font != ActiveFont) GUI.skin.font = ActiveFont;

        int key = Mathf.RoundToInt(screenH);
        if (StHero != null && styledH == key && styledLang == Loc.Current) return;
        styledH = key; styledLang = Loc.Current;
        U = screenH / 1080f;

        var lb = GUI.skin.label;
        var lead = Loc.IsArabic ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
        var trail = Loc.IsArabic ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight;
        // one style: its size as a fraction of the screen height, its weight, where it sits
        GUIStyle Mk(float size, bool bold, TextAnchor at, bool wrap = false, Font face = null)
        {
            var st = new GUIStyle(lb) { fontSize = Mathf.Max(9, Mathf.RoundToInt(screenH * size * (Loc.IsArabic || face ? 1f : 0.86f)))      /* English is set in capitals, which run wider */, alignment = at, wordWrap = wrap, clipping = TextClipping.Overflow, richText = false };
            if (face) { st.font = face; st.fontStyle = bold && face == EnFont ? FontStyle.Bold : FontStyle.Normal; }
            else if (Loc.IsArabic) { st.font = bold ? ArFontBold : ArFont; st.fontStyle = bold && ArFontBold == ArFont ? FontStyle.Bold : FontStyle.Normal; }
            else { st.font = EnFont; st.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal; }
            st.padding = new RectOffset(0, 0, 0, 0); st.margin = new RectOffset(0, 0, 0, 0);
            return st;
        }
        var mid = TextAnchor.MiddleCenter;

        // ---- the scale ----                 size     weight
        // A tighter scale than before, after the big shooters' menus: small, crisp type, a clear step between levels.
        StHero = Mk(0.064f, true, mid);                                   // the name of the game
        StHeroAr = Mk(0.072f, true, mid, false, ArFontBold);
        StHeroEn = Mk(0.030f, true, mid, false, EnFont);
        StTitle = Mk(0.030f, true, mid);                                  // the title of a screen
        StCardTitle = Mk(0.0250f, true, lead);                            // the title of a large card
        StBtn = Mk(0.0215f, true, mid);                                   // buttons, card names
        StBtnLead = Mk(0.0215f, true, lead);
        StCta = Mk(0.0250f, true, mid);                                   // the one button that starts things
        StSection = Mk(0.0190f, true, lead);                              // the heading over a group
        StBodyRight = Mk(0.0185f, false, TextAnchor.MiddleRight);         // running text
        StBodyLeft = Mk(0.0185f, false, TextAnchor.MiddleLeft);
        StBodyLead = Mk(0.0185f, false, lead);
        StTag = Mk(0.0165f, true, trail);                                 // a status word at the far end of a card
        StBtnSmall = Mk(0.0170f, true, mid);                              // the small buttons in a row
        StSub = Mk(0.0170f, false, mid, true);                            // a paragraph
        StSubLead = Mk(0.0165f, false, lead);
        StSmall = Mk(0.0160f, false, mid);                                // secondary lines
        StSmallLead = Mk(0.0160f, false, lead);
        StSmallWrap = Mk(0.0160f, false, lead, true);
        StMicroCenter = Mk(0.0140f, true, mid);                           // the smallest thing anywhere
        StMicroLead = Mk(0.0140f, false, lead);

        // ---- the same scale in the HUD ----
        StHudTitle = Mk(0.034f, true, mid);
        StHudMed = Mk(0.0225f, true, lead);
        StHudSmall = Mk(0.0195f, false, lead);
        StHudCenter = Mk(0.0205f, true, mid);
        StAmmoBig = Mk(0.046f, true, TextAnchor.MiddleRight, false, EnFont);
        StAmmoSub = Mk(0.023f, true, TextAnchor.MiddleLeft, false, EnFont);
    }

    /// <summary>One design unit: a pixel on a 1080-line screen.</summary>
    public static float U { get; private set; } = 1f;

    // a filled or outlined rounded rectangle (anti-aliased by the GUI shader itself)
    public static void Fill(Rect r, Color c, float radius, Texture tex = null)
    {
        GUI.color = Color.white;
        GUI.DrawTexture(r, tex ? tex : Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, 0f, radius);
    }
    public static void Stroke(Rect r, Color c, float width, float radius)
    {
        GUI.color = Color.white;
        GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, width, radius);
    }
    public static float Radius(Rect r) => Mathf.Clamp(Mathf.Min(r.height, r.width) * 0.2f, 3f, 12f * U);

    /// <summary>The heading over a group of controls: a short gold bar, then the words.</summary>
    public static void Section(Rect r, string text)
    {
        float bw = 4f * U, bh = r.height * 0.56f;
        Fill(new Rect(Loc.IsArabic ? r.xMax - bw : r.x, r.y + (r.height - bh) * 0.5f, bw, bh), Gold, bw * 0.5f);
        var tr = Loc.IsArabic ? new Rect(r.x, r.y, r.width - 14f * U, r.height) : new Rect(r.x + 14f * U, r.y, r.width - 14f * U, r.height);
        LabelShadow(tr, text, StSection, Gold);
    }

    /// <summary>A level bar (a weapon's damage, range, rate of fire): a track and how full it is.</summary>
    public static void Meter(Rect r, float v, Color c)
    {
        // the track a little brighter than it was (it vanished on the dark glass), the fill, and quarter marks cut
        // through both so a bar can be read against the next one at a glance
        Fill(r, new Color(1f, 1f, 1f, 0.16f), r.height * 0.5f);
        float fw = Mathf.Max(r.height, r.width * Mathf.Clamp01(v));
        Fill(new Rect(Loc.IsArabic ? r.xMax - fw : r.x, r.y, fw, r.height), c, r.height * 0.5f);
        float tw = Mathf.Max(1f, r.height * 0.28f);
        for (int i = 1; i < 4; i++) Fill(new Rect(r.x + r.width * i / 4f - tw * 0.5f, r.y, tw, r.height), new Color(0.03f, 0.035f, 0.04f, 0.85f), 0f);
        GUI.color = Color.white;
    }

    /// <summary>A stat bar with live preview delta (green gain / crimson reduction) when hovering an attachment in the Armoury.</summary>
    public static void MeterDelta(Rect r, float baseVal, float previewVal, Color baseCol)
    {
        float b = Mathf.Clamp01(baseVal), p = Mathf.Clamp01(previewVal);
        float rad = r.height * 0.5f;
        Fill(r, new Color(1f, 1f, 1f, 0.16f), rad);
        float lo = Mathf.Min(b, p), hi = Mathf.Max(b, p);
        if (lo > 0.005f)
        {
            float wLo = Mathf.Max(r.height, r.width * lo);
            Fill(new Rect(Loc.IsArabic ? r.xMax - wLo : r.x, r.y, wLo, r.height), baseCol, rad);
        }
        if (Mathf.Abs(p - b) > 0.005f)
        {
            Color dc = p > b ? Emerald : new Color(0.95f, 0.28f, 0.22f, 1f);
            float wLo = r.width * lo, wHi = r.width * hi, dw = Mathf.Max(2f, wHi - wLo);
            float dx = Loc.IsArabic ? r.xMax - wHi : r.x + wLo;
            Fill(new Rect(dx, r.y, dw, r.height), dc, rad * 0.6f);
        }
        float tw = Mathf.Max(1f, r.height * 0.28f);
        for (int i = 1; i < 4; i++) Fill(new Rect(r.x + r.width * i / 4f - tw * 0.5f, r.y, tw, r.height), new Color(0.03f, 0.035f, 0.04f, 0.85f), 0f);
        GUI.color = Color.white;
    }

    // ---- AAA Drawing Primitives ----

    public static void DrawMenuBackdrop(float w, float h, bool showcaseSide = false, bool light = false, bool pictures = false)
    {
        // Soft cinematic dark tint + vignette so the live HDRP Corniche seafront still breathes behind the glass
        // (lightest on the title page, whose picture is the point of it)
        // (over the combat pictures less: they are there to be seen, the glass and the shadowed text keep it readable)
        GUI.color = new Color(0.018f, 0.024f, 0.034f, light ? 0.30f : showcaseSide ? (pictures ? 0.40f : 0.56f) : pictures ? 0.50f : 0.78f);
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
        float rad = Radius(r);
        // the shadow it casts on what is behind it
        if (r.height > 30f * U) Fill(new Rect(r.x, r.y + 3f * U, r.width, r.height), new Color(0f, 0f, 0f, 0.30f * fill.a), rad);
        // selected / under the pointer: a soft glow round it
        if (brackets)
        {
            var g = leadingAccent ?? Gold; float o = 3f * U;
            Stroke(new Rect(r.x - o, r.y - o, r.width + o * 2, r.height + o * 2), new Color(g.r, g.g, g.b, 0.18f), o, rad + o);
        }
        // Phase 5: Real GPU Dual-Kawase Frosted Glass refraction slice behind translucent cards
        if (MenuGlassBlur.Ready && fill.a > 0.25f && fill.a < 0.96f && r.width > 48f * U && r.height > 24f * U)
            MenuGlassBlur.DrawFrostedSlice(r, Mathf.Clamp01((1f - fill.a) * 1.15f + 0.18f));
        // the glass: a little lighter at the top + subtle frosted micro-grain surface
        Fill(r, fill, rad, TexGradV);
        if (TexFrost && fill.a > 0.15f && r.width > 40f * U && r.height > 20f * U)
        {
            GUI.color = new Color(1f, 1f, 1f, 0.038f * fill.a);
            GUI.DrawTextureWithTexCoords(r, TexFrost, new Rect(0f, 0f, r.width / 96f, r.height / 96f));
        }
        // top-edge inner specular highlight hairline (AAA glassmorphism depth)
        if (fill.a > 0.20f && r.width > 24f * U)
        {
            float hiInset = Mathf.Min(rad, r.width * 0.25f);
            Fill(new Rect(r.x + hiInset, r.y + 1f, Mathf.Max(2f, r.width - hiInset * 2f), 1f), new Color(1f, 0.96f, 0.86f, 0.15f * fill.a), 0f);
        }
        Stroke(r, border, Mathf.Max(1f, Mathf.Round(borderThick * Mathf.Max(1f, U))), rad);
        // crisp tactical corner brackets when active/selected
        if (brackets && r.width > 64f * U && r.height > 28f * U)
        {
            var g = leadingAccent ?? Gold;
            float bl = Mathf.Clamp(Mathf.Min(r.width, r.height) * 0.14f, 7f * U, 14f * U);
            DrawBrackets(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), new Color(g.r, g.g, g.b, 0.72f), bl, Mathf.Max(1.5f, 1.8f * U));
        }
        // the accent on the leading edge (right in Arabic, left in English)
        if (leadingAccent.HasValue)
        {
            float bw = Mathf.Max(3f, 4f * U), inset = Mathf.Max(rad * 0.9f, r.height * 0.2f);
            Fill(new Rect(Loc.IsArabic ? r.xMax - bw - 5f * U : r.x + 5f * U, r.y + inset, bw, r.height - inset * 2f), leadingAccent.Value, bw * 0.5f);
        }
        GUI.color = Color.white;
    }

    /// <summary>Draws a diagonal golden light sweep gliding across a hovered card/button.</summary>
    public static void DrawHoverSheen(Rect r, float sweep01, Color accent)
    {
        if (!TexSheen || sweep01 <= 0.001f || sweep01 >= 0.999f || r.width < 20f || r.height < 12f) return;
        float sw = Mathf.Clamp(r.width * 0.38f, 48f * U, 180f * U);
        float sx = Mathf.Lerp(r.x - sw, r.xMax, sweep01);
        float x0 = Mathf.Max(r.x, sx), x1 = Mathf.Min(r.xMax, sx + sw);
        if (x1 <= x0 + 1f) return;
        float u0 = (x0 - sx) / sw, u1 = (x1 - sx) / sw;
        float env = Mathf.Sin(sweep01 * Mathf.PI);
        GUI.color = new Color(accent.r, accent.g, accent.b, 0.24f * env);
        GUI.DrawTextureWithTexCoords(new Rect(x0, r.y + 1f, x1 - x0, r.height - 2f), TexSheen, new Rect(u0, 0f, u1 - u0, 1f));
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
        // Phase 5: Soft horizontal Anamorphic Lens Flare behind the golden emblem
        if (TexFlare)
        {
            float fw = width * 1.65f, fh = Mathf.Max(14f, 18f * U);
            GUI.color = new Color(Gold.r, Gold.g, Gold.b, 0.34f);
            GUI.DrawTexture(new Rect(x + width * 0.5f - fw * 0.5f, y - fh * 0.5f + 1f, fw, fh), TexFlare);
        }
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

    /// <summary>Phase 6: Luminous 4K cinema title typography — soft outer glow + deep drop shadow + crisp foreground glyph.</summary>
    public static void LabelGlow(Rect r, string text, GUIStyle style, Color c, Color glowCol, float glowAlpha = 0.28f)
    {
        float g = Mathf.Max(1.5f, 2.2f * U);
        GUI.color = new Color(glowCol.r, glowCol.g, glowCol.b, glowAlpha * c.a);
        GUI.Label(new Rect(r.x - g, r.y, r.width, r.height), text, style);
        GUI.Label(new Rect(r.x + g, r.y, r.width, r.height), text, style);
        GUI.Label(new Rect(r.x, r.y - g * 0.6f, r.width, r.height), text, style);
        LabelShadow(r, text, style, c, 2.4f);
    }

    public static void LabelShadow(Rect r, string text, GUIStyle style, Color c, float offset = 1.5f)
    {
        GUI.color = new Color(0f, 0f, 0f, 0.70f * c.a);
        GUI.Label(new Rect(r.x, r.y + offset * Mathf.Max(1f, U), r.width, r.height), text, style);
        GUI.color = c;
        GUI.Label(r, text, style);
        GUI.color = Color.white;
    }

    // ---- How a control answers the hand ----
    // Under the pointer it eases in (fast) and out (slower) instead of snapping; held down it sinks a pixel and darkens.

    static readonly Dictionary<long, float> hoverT = new();
    static readonly Dictionary<long, bool> hoverWas = new();
    static readonly Dictionary<long, float> hoverAt = new();

    static long RectKey(Rect r) =>
        ((long)Mathf.RoundToInt(r.x) * 73856093L) ^ ((long)Mathf.RoundToInt(r.y) * 19349663L)
        ^ ((long)Mathf.RoundToInt(r.width) * 83492791L) ^ Mathf.RoundToInt(r.height);

    /// <summary>0..1: how far the control in r has come into its hover look (eased, per control), plus triggers hover audio & sheen sweep.</summary>
    public static float Hover(Rect r, bool on)
    {
        long key = RectKey(r);
        hoverT.TryGetValue(key, out float t);
        if (Event.current.type == EventType.Repaint)
        {
            hoverWas.TryGetValue(key, out bool was);
            if (on && !was) { MenuAudio.Hover(); hoverAt[key] = Time.unscaledTime; }
            hoverWas[key] = on;
            float target = on ? 1f : 0f, tau = on ? 0.05f : 0.11f;
            t = Mathf.Lerp(t, target, 1f - Mathf.Exp(-Time.unscaledDeltaTime / tau));
            if (Mathf.Abs(t - target) < 0.01f) t = target;
            hoverT[key] = t;
        }
        return t;
    }

    /// <summary>Returns 0..1 sheen sweep progress triggered when pointer enters r (lasts 0.42 s).</summary>
    public static float HoverSweep(Rect r)
    {
        if (!hoverAt.TryGetValue(RectKey(r), out float at)) return 1f;
        return Mathf.Clamp01((Time.unscaledTime - at) / 0.42f);
    }

    public static bool MouseHeld => UnityEngine.InputSystem.Mouse.current != null && UnityEngine.InputSystem.Mouse.current.leftButton.isPressed;

    public static Color A(Color c, float a) => new(c.r, c.g, c.b, a);

    /// <summary>The fill of a selected control, tinted from its own accent (gold, green, red...).</summary>
    public static Color SelectedFill(Color accent) => new(Mathf.Lerp(0.050f, accent.r, 0.19f), Mathf.Lerp(0.062f, accent.g, 0.19f), Mathf.Lerp(0.080f, accent.b, 0.19f), 0.97f);

    public struct Btn { public bool over, down; public float k; public Rect content; public Color text; }

    /// <summary>
    /// The frame of every plain button: rest, hover (eased), held, selected. An "action" button (one that opens
    /// another screen) shows its accent even at rest, so it never reads as a disabled box.
    /// Draw the content into .content with .text, then take the click with GUI.Button(r, none, none).
    /// </summary>
    public static Btn ButtonFrame(Rect r, bool active, Color accent, bool action = false)
    {
        var b = new Btn { over = r.Contains(Event.current.mousePosition) };
        b.k = Hover(r, b.over); b.down = b.over && MouseHeld;
        Color rest = action ? new Color(Mathf.Lerp(Obsidian.r, accent.r, 0.07f), Mathf.Lerp(Obsidian.g, accent.g, 0.07f), Mathf.Lerp(Obsidian.b, accent.b, 0.07f), Obsidian.a) : Obsidian;
        Color fill = active ? SelectedFill(accent) : Color.Lerp(rest, HoverFill, b.k);
        if (b.down) fill = new Color(fill.r * 0.78f, fill.g * 0.78f, fill.b * 0.78f, fill.a);
        Color bdr = active ? accent : Color.Lerp(action ? A(accent, 0.46f) : BorderDim, A(accent, 0.80f), b.k);
        DrawGlassPanel(r, fill, bdr, active ? accent : (Color?)null, brackets: active, borderThick: active ? 1.8f : 1f);   // hover changes colour only, never size
        if (b.k > 0.05f) DrawHoverSheen(r, HoverSweep(r), accent);
        b.content = b.down ? new Rect(r.x, r.y + Mathf.Max(1f, U), r.width, r.height) : r;
        Color restText = action ? Color.Lerp(TextMain, accent, 0.30f) : TextMain;
        b.text = active ? Color.white : Color.Lerp(restText, Color.white, b.k);
        return b;
    }

    /// <summary>A button's words, centred, with an optional icon before them (on the leading side) and an optional
    /// arrow: glyph -1 = "back" before the words, +1 = "go on" after them.</summary>
    public static void ButtonContent(Rect r, string label, GUIStyle st, Color text, Texture2D icon = null, Color? iconCol = null, int glyph = 0)
    {
        float textW = st.CalcSize(new GUIContent(label)).x;
        float iconSz = icon ? Mathf.Round(r.height * 0.44f) : glyph != 0 ? Mathf.Round(st.fontSize * 0.62f) : 0f;
        float gap = iconSz > 0 ? Mathf.Round(st.fontSize * 0.55f) : 0f;
        float total = iconSz + gap + textW, x0 = r.center.x - total * 0.5f;
        // the icon/arrow sits before the words in reading order: on the right in Arabic, on the left in English;
        // the "go on" arrow sits after them
        bool slotRight = (glyph == 1) ? !Loc.IsArabic : Loc.IsArabic;
        float slotX = slotRight ? x0 + total - iconSz : x0, textX = slotRight ? x0 : x0 + iconSz + gap;
        LabelShadow(new Rect(textX, r.y, textW, r.height), label, st, text);     // st is a centred style (StBtnSmall, StBtn, StCta)
        if (iconSz <= 0) return;
        var slot = new Rect(slotX, r.center.y - iconSz * 0.5f, iconSz, iconSz);
        if (icon) { GUI.color = iconCol ?? text; GUI.DrawTexture(slot, icon, ScaleMode.ScaleToFit); GUI.color = Color.white; }
        else Chevron(slot.center, iconSz, iconCol ?? text, pointRight: glyph == 1 ? !Loc.IsArabic : Loc.IsArabic);
    }

    /// <summary>A drawn arrowhead (two strokes meeting at a tip), pointing right or left.</summary>
    public static void Chevron(Vector2 c, float size, Color col, bool pointRight, float thick = 0f)
    {
        float t = thick > 0 ? thick : Mathf.Max(2f, size * 0.17f), len = size * 0.62f, dir = pointRight ? 1f : -1f;
        var tip = new Vector2(c.x + dir * size * 0.22f, c.y);
        var bar = pointRight ? new Rect(tip.x - len, tip.y - t * 0.5f, len + t * 0.35f, t) : new Rect(tip.x - t * 0.35f, tip.y - t * 0.5f, len + t * 0.35f, t);
        var prev = GUI.matrix;
        GUIUtility.RotateAroundPivot(45f, tip); Fill(bar, col, t * 0.5f); GUI.matrix = prev;
        GUIUtility.RotateAroundPivot(-45f, tip); Fill(bar, col, t * 0.5f); GUI.matrix = prev;
        GUI.color = Color.white;
    }

    /// <summary>The "this opens something" arrow at the trailing edge of a big card (left in Arabic, right in English).</summary>
    public static void GoArrow(Rect card, float k, Color accent)
    {
        float sz = Mathf.Round(Mathf.Clamp(card.height * 0.20f, 14f * U, 26f * U)), inset = 22f * U;
        var c = new Vector2(Loc.IsArabic ? card.x + inset + sz * 0.5f : card.xMax - inset - sz * 0.5f, card.center.y);
        Chevron(c, sz, Color.Lerp(new Color(1f, 1f, 1f, 0.28f), accent, k), pointRight: !Loc.IsArabic);
    }
    public static float GoArrowRoom => 56f * U;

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

        // 5b. Diagonal golden sheen streak for hover sweeps
        TexSheen = new Texture2D(64, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var shpx = new Color[64 * 32];
        for (int y = 0; y < 32; y++) for (int x = 0; x < 64; x++)
        {
            float u = (x + 0.5f) / 64f, v = (y + 0.5f) / 32f;
            float diag = (u - 0.5f) + (v - 0.5f) * 0.42f;
            float a = Mathf.Clamp01(1f - Mathf.Abs(diag) * 4.2f);
            shpx[y * 64 + x] = new Color(1f, 0.96f, 0.85f, a * a);
        }
        TexSheen.SetPixels(shpx); TexSheen.Apply();

        // 5c. Subtle frosted glass micro-grain tile
        TexFrost = new Texture2D(64, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat };
        var frpx = new Color[64 * 64];
        var frng = new System.Random(9001);
        for (int i = 0; i < frpx.Length; i++)
        {
            float n = 0.35f + 0.65f * (float)frng.NextDouble();
            frpx[i] = new Color(n, n, n, 1f);
        }
        TexFrost.SetPixels(frpx); TexFrost.Apply();

        // 5d. Horizontal Anamorphic Cinema Lens Flare streak (Phase 5)
        TexFlare = new Texture2D(128, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var flpx = new Color[128 * 32];
        for (int y = 0; y < 32; y++) for (int x = 0; x < 128; x++)
        {
            float dx = (x + 0.5f) / 64f - 1f, dy = (y + 0.5f) / 16f - 1f;
            float streak = Mathf.Exp(-dx * dx * 3.8f) * Mathf.Exp(-dy * dy * 16.0f);
            float core = Mathf.Exp(-(dx * dx * 28f + dy * dy * 8f));
            float a = Mathf.Clamp01(streak * 0.65f + core * 0.85f);
            flpx[y * 128 + x] = new Color(1f, 0.94f, 0.78f, a);
        }
        TexFlare.SetPixels(flpx); TexFlare.Apply();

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
        // the power mark (quit): a ring open at the top with a stroke down into it
        IcPower = MakeIcon(64, (u, v) =>
        {
            float dx = u - 0.5f, dy = v - 0.46f, r = Mathf.Sqrt(dx * dx + dy * dy);
            bool ring = r > 0.26f && r < 0.345f && !(dy > 0f && Mathf.Abs(dx) < 0.15f);
            bool stem = Mathf.Abs(dx) < 0.042f && dy > 0.02f && dy < 0.42f;
            return (ring || stem) ? 1f : 0f;
        });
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
