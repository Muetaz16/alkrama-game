using UnityEngine;

// Tactical Satellite War-Room Map (Phases 2 + 5) for the Mission Select screen of Price of Dignity / ثمن الكرامة.
// Loads the real OpenStreetMap-derived dark satellite map of Benghazi Corniche, Al-Sabri & Sidi Khreibish
// (Resources/UI/benghazi_tactical_map.png) with interactive Zoom & Drag Pan, a live rotating green/gold
// radar sweep cone, animated amphibious insertion route from the Mediterranean sea onto the Corniche,
// hostile sector indicators, pulsing chapter beacons, and live sector intel cards.
public static class TacticalMapView
{
    public struct SectorInfo
    {
        public string titleAr, titleEn, descAr, descEn;
        public string sectorAr, sectorEn, gps, weatherAr, weatherEn, threatAr, threatEn;
        public Vector2 mapUv; // normalized (0..1, 0..1 top-down)
        public bool unlocked, soon;
    }

    static Texture2D mapTex, radarTex, sweepTex;
    static bool built;
    static float mapZoom = 1f;
    static Vector2 mapPan = Vector2.zero;
    static bool dragging;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        mapTex = radarTex = sweepTex = null;
        built = false;
        mapZoom = 1f;
        mapPan = Vector2.zero;
        dragging = false;
    }

    static void Ensure()
    {
        if (built) return;
        built = true;

        // 1. Load real OSM Benghazi Corniche & Old City dark tactical satellite map (fallback if missing)
        mapTex = Resources.Load<Texture2D>("UI/benghazi_tactical_map");
        if (!mapTex) mapTex = BuildFallbackMap();

        // 2. Soft radial pulse ring texture
        const int R = 64;
        radarTex = new Texture2D(R, R, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var rpx = new Color[R * R];
        for (int y = 0; y < R; y++) for (int x = 0; x < R; x++)
        {
            float dx = (x + 0.5f) / (R * 0.5f) - 1f, dy = (y + 0.5f) / (R * 0.5f) - 1f;
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float ring = Mathf.Clamp01(1f - Mathf.Abs(r - 0.82f) * 10f);
            float fill = Mathf.Clamp01(1f - r) * 0.25f;
            rpx[y * R + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(ring + fill));
        }
        radarTex.SetPixels(rpx); radarTex.Apply();

        // 3. Rotating Tactical Radar Sweep Wedge texture (Phase 5)
        const int S = 128;
        sweepTex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var spx = new Color[S * S];
        for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
        {
            float dx = (x + 0.5f) / (S * 0.5f) - 1f, dy = (y + 0.5f) / (S * 0.5f) - 1f;
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            if (r > 1f) { spx[y * S + x] = Color.clear; continue; }
            float ang = Mathf.Atan2(dy, dx); // -pi..pi
            if (ang < 0f) ang += Mathf.PI * 2f;
            // 55-degree trailing wedge fading from sharp leading ray
            float wedge = ang < 0.95f ? Mathf.Pow(1f - ang / 0.95f, 2.2f) : 0f;
            float edge = Mathf.Clamp01(1f - r) * Mathf.Clamp01(r * 6f);
            float rim = Mathf.Clamp01(1f - Mathf.Abs(r - 0.96f) * 24f) * 0.35f;
            float a = Mathf.Clamp01(wedge * edge * 0.55f + rim * wedge);
            spx[y * S + x] = new Color(0.26f, 0.92f, 0.54f, a);
        }
        sweepTex.SetPixels(spx); sweepTex.Apply();
    }

    static Texture2D BuildFallbackMap()
    {
        const int W = 256, H = 180;
        var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[W * H];
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
        {
            float u = x / (float)W, v = 1f - y / (float)H;
            bool sea = u < 0.34f;
            Color c = sea ? new Color(0.04f, 0.08f, 0.13f, 1f) : new Color(0.11f, 0.10f, 0.09f, 1f);
            if (x % 32 == 0 || y % 32 == 0) c = Color.Lerp(c, Color.white, 0.08f);
            px[y * W + x] = c;
        }
        t.SetPixels(px); t.Apply();
        return t;
    }

    static void DrawLine(Vector2 a, Vector2 b, Color c, float width)
    {
        var d = b - a; float len = d.magnitude; if (len < 0.5f) return;
        var prev = GUI.matrix;
        GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, a);
        GUI.color = Color.white;
        GUI.DrawTexture(new Rect(a.x, a.y - width * 0.5f, len, width), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, 0f, 0f);
        GUI.matrix = prev;
    }

    static void DrawDashed(Vector2 a, Vector2 b, Color c, float width, float segLen)
    {
        var d = b - a; float len = d.magnitude; if (len < 1f) return;
        var dir = d / len;
        for (float t = 0f; t < len; t += segLen * 2f)
        {
            float t2 = Mathf.Min(len, t + segLen);
            DrawLine(a + dir * t, a + dir * t2, c, width);
        }
    }

    /// <summary>Draws the interactive Real Benghazi Tactical Satellite War-Room Map with Zoom/Pan, Radar Sweep & Animated Briefing.
    /// Returns the index of a sector pin if clicked, or -1.</summary>
    public static int Draw(Rect r, SectorInfo[] sectors, int focused)
    {
        Ensure();
        float u = UiKit.U;
        focused = Mathf.Clamp(focused, 0, sectors.Length - 1);

        UiKit.DrawGlassPanel(r, UiKit.ObsidianDeep, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.50f), UiKit.Gold, brackets: true);

        float pad = 12f * u;
        float intelH = Mathf.Clamp(r.height * 0.30f, 130f * u, 210f * u);
        var mapR = new Rect(r.x + pad, r.y + pad, r.width - pad * 2f, r.height - intelH - pad * 3f);

        // Interactive Zoom & Drag Pan inside the satellite map viewport (Phase 5)
        var ev = Event.current;
        if (ev.type == EventType.ScrollWheel && mapR.Contains(ev.mousePosition))
        {
            mapZoom = Mathf.Clamp(mapZoom - ev.delta.y * 0.14f, 1f, 2.5f);
            float maxP = (1f - 1f / mapZoom) * 0.5f;
            mapPan.x = Mathf.Clamp(mapPan.x, -maxP, maxP);
            mapPan.y = Mathf.Clamp(mapPan.y, -maxP, maxP);
            ev.Use();
        }
        else if (ev.type == EventType.MouseDown && ev.button == 0 && mapR.Contains(ev.mousePosition) && mapZoom > 1.01f)
        {
            dragging = true;
        }
        else if (ev.type == EventType.MouseUp && dragging) dragging = false;
        else if (ev.type == EventType.MouseDrag && dragging)
        {
            float maxP = (1f - 1f / mapZoom) * 0.5f;
            mapPan.x = Mathf.Clamp(mapPan.x - ev.delta.x / (mapR.width * mapZoom), -maxP, maxP);
            mapPan.y = Mathf.Clamp(mapPan.y - ev.delta.y / (mapR.height * mapZoom), -maxP, maxP);
            ev.Use();
        }

        // Compute zoomed/panned UV window
        float invZ = 1f / mapZoom;
        float uvX = 0.5f + mapPan.x - invZ * 0.5f;
        float uvYTop = 0.5f + mapPan.y - invZ * 0.5f; // top-down normalized
        float uvYBot = 1f - (uvYTop + invZ);           // bottom-up for DrawTextureWithTexCoords

        GUI.BeginGroup(mapR);
        var localR = new Rect(0, 0, mapR.width, mapR.height);
        GUI.color = Color.white;
        GUI.DrawTextureWithTexCoords(localR, mapTex, new Rect(uvX, uvYBot, invZ, invZ), true);

        Vector2 MapToLocal(Vector2 norm) => new Vector2((norm.x - uvX) / invZ * mapR.width, (norm.y - uvYTop) / invZ * mapR.height);

        float now = Time.unscaledTime;

        // Animated Amphibious Insertion Route (Mediterranean Sea -> Corniche Beachhead -> Sidi Khreibish Lighthouse)
        {
            var seaStart = MapToLocal(new Vector2(0.11f, 0.72f));
            var beach = MapToLocal(new Vector2(0.35f, 0.62f));
            var target = MapToLocal(sectors[0].mapUv);
            Color routeCol = new(0.26f, 0.78f, 1f, 0.80f);
            DrawDashed(seaStart, beach, routeCol, Mathf.Max(2f, 2.2f * u), 8f * u);
            DrawDashed(beach, target, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.85f), Mathf.Max(2f, 2.2f * u), 8f * u);
            // Animated tactical assault beacon moving along insertion vector
            float prog = Mathf.Repeat(now * 0.42f, 1f);
            Vector2 animPt = prog < 0.5f ? Vector2.Lerp(seaStart, beach, prog * 2f) : Vector2.Lerp(beach, target, (prog - 0.5f) * 2f);
            UiKit.Fill(new Rect(animPt.x - 5f * u, animPt.y - 5f * u, 10f * u, 10f * u), Color.white, 5f * u);
            UiKit.Fill(new Rect(animPt.x - 3.5f * u, animPt.y - 3.5f * u, 7f * u, 7f * u), routeCol, 3.5f * u);

            // Red hostile cluster indicators in Sidi Khreibish ruins
            Vector2[] hostiles = { new(0.46f, 0.36f), new(0.55f, 0.54f), new(0.68f, 0.44f) };
            for (int hIdx = 0; hIdx < hostiles.Length; hIdx++)
            {
                var hp = MapToLocal(hostiles[hIdx]);
                float hpulse = 0.45f + 0.55f * Mathf.Sin(now * 3.2f + hIdx * 1.4f);
                UiKit.Fill(new Rect(hp.x - 8f * u, hp.y - 8f * u, 16f * u, 16f * u), new Color(0.92f, 0.20f, 0.16f, 0.22f * hpulse), 8f * u);
                UiKit.Fill(new Rect(hp.x - 3f * u, hp.y - 3f * u, 6f * u, 6f * u), new Color(1f, 0.32f, 0.24f, 0.85f * hpulse), 3f * u);
            }
        }

        // Live Rotating Radar Sweep centered on the focused sector (Phase 5)
        {
            var fc = MapToLocal(sectors[focused].mapUv);
            float sweepR = Mathf.Min(mapR.width, mapR.height) * 0.34f;
            var prevM = GUI.matrix;
            GUIUtility.RotateAroundPivot(now * 48f, fc);
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(fc.x - sweepR, fc.y - sweepR, sweepR * 2f, sweepR * 2f), sweepTex);
            GUI.matrix = prevM;
        }

        // Operational advance lines connecting chapters
        for (int i = 0; i < sectors.Length - 1; i++)
        {
            bool activeEdge = (i == focused || i + 1 == focused);
            Color lc = activeEdge ? new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.78f) : new Color(0.85f, 0.88f, 0.92f, 0.25f);
            DrawDashed(MapToLocal(sectors[i].mapUv), MapToLocal(sectors[i + 1].mapUv), lc, Mathf.Max(1.5f, 1.8f * u), 7f * u);
        }

        // Interactive Mission Pins
        int clicked = -1;
        for (int i = 0; i < sectors.Length; i++)
        {
            var s = sectors[i];
            var p = MapToLocal(s.mapUv);
            bool isFoc = (i == focused);
            Color pc = s.unlocked ? UiKit.Emerald : isFoc ? UiKit.Gold : new Color(0.78f, 0.82f, 0.86f, 0.72f);

            if (isFoc || s.unlocked)
            {
                float wave = Mathf.Repeat(now * 0.85f + i * 0.23f, 1f);
                float rad = Mathf.Lerp(14f, isFoc ? 48f : 32f, wave) * u;
                GUI.color = new Color(pc.r, pc.g, pc.b, (1f - wave) * (isFoc ? 0.85f : 0.45f));
                GUI.DrawTexture(new Rect(p.x - rad, p.y - rad, rad * 2f, rad * 2f), radarTex);
            }

            float dot = (isFoc ? 15f : 11f) * u;
            var pinR = new Rect(p.x - dot * 0.5f, p.y - dot * 0.5f, dot, dot);
            UiKit.Fill(pinR, pc, dot * 0.5f);
            UiKit.Stroke(new Rect(pinR.x - 2f * u, pinR.y - 2f * u, pinR.width + 4f * u, pinR.height + 4f * u),
                new Color(1f, 1f, 1f, isFoc ? 0.92f : 0.45f), Mathf.Max(1f, 1.5f * u), dot * 0.5f + 2f * u);

            var numR = new Rect(p.x - 28f * u, p.y - dot * 0.5f - 22f * u, 56f * u, 20f * u);
            UiKit.LabelShadow(numR, $"0{i + 1}", UiKit.StMicroCenter, isFoc ? Color.white : pc);

            var hitR = new Rect(p.x - 22f * u, p.y - 22f * u, 44f * u, 44f * u);
            if (GUI.Button(hitR, GUIContent.none, GUIStyle.none)) { MenuAudio.Click(); clicked = i; }
        }

        // Top header + Zoom buttons inside map
        var hdr = new Rect(12f * u, 8f * u, mapR.width - 110f * u, 24f * u);
        UiKit.LabelShadow(hdr, UiKit.Tx("غرفة العمليات  ·  خريطة الأقمار الصناعية لبنغازي", "TACTICAL WAR ROOM  ·  BENGHAZI REAL SATELLITE GRID"),
            UiKit.StMicroLead, UiKit.Gold);

        float zb = 24f * u, zbx = Loc.IsArabic ? 10f * u : mapR.width - zb * 3f - 18f * u;
        if (MapMiniBtn(new Rect(zbx, 8f * u, zb, zb), "+")) mapZoom = Mathf.Clamp(mapZoom + 0.35f, 1f, 2.5f);
        if (MapMiniBtn(new Rect(zbx + zb + 4f * u, 8f * u, zb, zb), "−"))
        {
            mapZoom = Mathf.Clamp(mapZoom - 0.35f, 1f, 2.5f);
            float maxP = (1f - 1f / mapZoom) * 0.5f;
            mapPan.x = Mathf.Clamp(mapPan.x, -maxP, maxP); mapPan.y = Mathf.Clamp(mapPan.y, -maxP, maxP);
        }
        if (MapMiniBtn(new Rect(zbx + (zb + 4f * u) * 2f, 8f * u, zb, zb), "1×")) { mapZoom = 1f; mapPan = Vector2.zero; }

        // Bottom GPS + Zoom scale readout inside map
        var sel = sectors[focused];
        var gpsR = new Rect(12f * u, mapR.height - 24f * u, mapR.width - 24f * u, 20f * u);
        UiKit.LabelShadow(gpsR, $"GPS  {sel.gps}   ·   ZOOM {mapZoom:F1}x   ·   N ↑",
            new GUIStyle(UiKit.StMicroLead) { font = UiKit.EnFont, alignment = TextAnchor.MiddleLeft },
            new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.85f));
        GUI.EndGroup();

        UiKit.Stroke(mapR, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.42f), Mathf.Max(1f, u), 8f * u);

        // Sector Intel Briefing Panel underneath the map
        var intelR = new Rect(r.x + pad, mapR.yMax + pad, r.width - pad * 2f, intelH);
        UiKit.DrawGlassPanel(intelR, UiKit.Obsidian, sel.unlocked ? UiKit.Emerald : UiKit.GoldSoft, sel.unlocked ? UiKit.Emerald : UiKit.Gold);
        float ip = 16f * u;
        UiKit.LabelShadow(new Rect(intelR.x + ip, intelR.y + intelH * 0.08f, intelR.width - ip * 2f, intelH * 0.24f),
            UiKit.Tx(sel.sectorAr, sel.sectorEn), UiKit.StSection, UiKit.Gold);
        UiKit.LabelShadow(new Rect(intelR.x + ip, intelR.y + intelH * 0.34f, intelR.width - ip * 2f, intelH * 0.34f),
            UiKit.Tx(sel.descAr, sel.descEn), UiKit.StSmallWrap, UiKit.TextMain);

        float chipY = intelR.y + intelH * 0.72f, chipH = intelH * 0.22f, chipW = (intelR.width - ip * 2f - 10f * u) * 0.5f;
        var c1 = new Rect(Loc.IsArabic ? intelR.xMax - ip - chipW : intelR.x + ip, chipY, chipW, chipH);
        var c2 = new Rect(Loc.IsArabic ? intelR.x + ip : intelR.x + ip + chipW + 10f * u, chipY, chipW, chipH);
        UiKit.Fill(c1, new Color(1f, 1f, 1f, 0.06f), 5f * u);
        UiKit.LabelShadow(c1, UiKit.Tx(sel.weatherAr, sel.weatherEn), UiKit.StMicroCenter, UiKit.TextMuted);
        UiKit.Fill(c2, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.12f), 5f * u);
        UiKit.LabelShadow(c2, UiKit.Tx(sel.threatAr, sel.threatEn), UiKit.StMicroCenter, sel.unlocked ? UiKit.Emerald : UiKit.Gold);

        GUI.color = Color.white;
        return clicked;
    }

    static bool MapMiniBtn(Rect r, string label)
    {
        bool hov = r.Contains(Event.current.mousePosition);
        UiKit.Fill(r, hov ? UiKit.HoverFill : new Color(0.02f, 0.03f, 0.045f, 0.85f), 4f * UiKit.U);
        UiKit.Stroke(r, hov ? UiKit.Gold : UiKit.GoldSoft, 1f, 4f * UiKit.U);
        UiKit.LabelShadow(r, label, UiKit.StMicroCenter, hov ? Color.white : UiKit.Gold, 0f);
        bool c = GUI.Button(r, GUIContent.none, GUIStyle.none);
        if (c) MenuAudio.Click();
        return c;
    }
}
