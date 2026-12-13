using UnityEngine;

// Living Battlefield Atmosphere & Tactical Libyan Identity Overlay for the menus.
// Renders zero-allocation per-frame:
//   - 56 rising golden/orange combat embers with organic wind drift & pointer parallax
//   - 26 subtle sunlit battle dust motes
//   - 3 drifting low-opacity atmospheric combat smoke wisps
//   - Subtle animated film grain unifying key-art & UI glass
//   - Quiet tactical Benghazi Lighthouse telemetry + muted Libyan tricolor identity hairline
public static class MenuAtmosphere
{
    struct Particle
    {
        public float x, y, vx, vy, size, phase, speed, depth;
        public bool ember;
    }

    const int EmberCount = 56, DustCount = 26, Total = EmberCount + DustCount;
    static Particle[] pts;
    static Texture2D texSpark, texSmoke, texGrain;
    static bool built;
    static Vector2 smoothMouse;
    static int lastFrame = -1;

    static readonly Color LibyaRed = new(0.76f, 0.14f, 0.14f, 0.72f);
    static readonly Color LibyaBlack = new(0.06f, 0.065f, 0.075f, 0.82f);
    static readonly Color LibyaGreen = new(0.14f, 0.56f, 0.25f, 0.72f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        pts = null;
        texSpark = texSmoke = texGrain = null;
        built = false;
        smoothMouse = Vector2.zero;
        lastFrame = -1;
    }

    static void Ensure()
    {
        if (built) return;
        built = true;

        // Deterministic PRNG so screenshots and startup look consistently cinematic
        var rng = new System.Random(20140516);
        pts = new Particle[Total];
        for (int i = 0; i < Total; i++)
        {
            bool ember = i < EmberCount;
            float depth = 0.35f + (float)rng.NextDouble() * 0.65f;
            pts[i] = new Particle
            {
                x = (float)rng.NextDouble(),
                y = (float)rng.NextDouble(),
                vx = ember ? (0.010f + (float)rng.NextDouble() * 0.022f) * depth : (-0.008f + (float)rng.NextDouble() * 0.016f),
                vy = ember ? -(0.024f + (float)rng.NextDouble() * 0.055f) * depth : -(0.004f + (float)rng.NextDouble() * 0.012f),
                size = ember ? (2.2f + (float)rng.NextDouble() * 5.2f) * depth : (2.5f + (float)rng.NextDouble() * 5.5f) * depth,
                phase = (float)rng.NextDouble() * 6.283f,
                speed = 1.4f + (float)rng.NextDouble() * 3.2f,
                depth = depth,
                ember = ember
            };
        }

        // 1. Soft radial glowing ember/spark sprite
        texSpark = new Texture2D(32, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var spx = new Color[32 * 32];
        for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++)
        {
            float dx = (x + 0.5f) / 16f - 1f, dy = (y + 0.5f) / 16f - 1f;
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float core = Mathf.Clamp01(1f - r * 1.9f);
            float halo = Mathf.Clamp01(1f - r);
            float a = core * core * 0.85f + halo * halo * halo * 0.45f;
            spx[y * 32 + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
        }
        texSpark.SetPixels(spx); texSpark.Apply();

        // 2. Soft drifting smoke wisp sprite
        texSmoke = new Texture2D(96, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var mpx = new Color[96 * 64];
        for (int y = 0; y < 64; y++) for (int x = 0; x < 96; x++)
        {
            float u = (x + 0.5f) / 96f, v = (y + 0.5f) / 64f;
            float dx = (u - 0.5f) * 2f, dy = (v - 0.5f) * 2f;
            float rad = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
            float n = Mathf.PerlinNoise(u * 4.5f + 1.3f, v * 3.2f + 4.7f) * 0.65f
                    + Mathf.PerlinNoise(u * 9.0f + 7.1f, v * 6.5f + 2.2f) * 0.35f;
            float a = rad * rad * (0.4f + 0.8f * n);
            mpx[y * 96 + x] = new Color(0.88f, 0.84f, 0.78f, Mathf.Clamp01(a));
        }
        texSmoke.SetPixels(mpx); texSmoke.Apply();

        // 3. Tileable fine film grain
        texGrain = new Texture2D(128, 128, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
        var gpx = new Color[128 * 128];
        for (int i = 0; i < gpx.Length; i++)
        {
            float v = (float)rng.NextDouble();
            gpx[i] = new Color(v, v, v, 1f);
        }
        texGrain.SetPixels(gpx); texGrain.Apply();
    }

    /// <summary>Draws living battlefield embers, dust, atmospheric smoke drift, and fine film grain over the backdrop.</summary>
    public static void DrawAtmosphere(float w, float h, bool light = false)
    {
        if (Event.current.type != EventType.Repaint) return;
        Ensure();

        float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
        float t = Time.unscaledTime;

        if (lastFrame != Time.frameCount)
        {
            lastFrame = Time.frameCount;
            var mp = Event.current.mousePosition;
            var target = new Vector2(Mathf.Clamp(mp.x / Mathf.Max(1f, w) - 0.5f, -0.5f, 0.5f),
                                     Mathf.Clamp(mp.y / Mathf.Max(1f, h) - 0.5f, -0.5f, 0.5f));
            smoothMouse = Vector2.Lerp(smoothMouse, target, 1f - Mathf.Exp(-dt * 3f));

            for (int i = 0; i < Total; i++)
            {
                ref var p = ref pts[i];
                float sway = Mathf.Sin(t * p.speed * 0.55f + p.phase) * (p.ember ? 0.012f : 0.005f);
                p.x += (p.vx + sway) * dt;
                p.y += p.vy * dt;
                if (p.y < -0.05f) { p.y = 1.05f; p.x = Mathf.Repeat(p.x + 0.37f, 1f); }
                if (p.x > 1.06f) p.x -= 1.12f;
                else if (p.x < -0.06f) p.x += 1.12f;
            }
        }

        var prevCol = GUI.color;
        float u = Mathf.Max(0.75f, UiKit.U);

        // 1. Subtle drifting combat smoke wisps along the lower third
        for (int s = 0; s < 3; s++)
        {
            float sw = w * (0.58f + s * 0.14f), sh = h * (0.34f + s * 0.07f);
            float drift = Mathf.Repeat(t * (0.011f + s * 0.0045f) + s * 0.36f, 1.45f) - 0.25f;
            float sx = drift * w - sw * 0.5f - smoothMouse.x * (18f + s * 10f) * u;
            float sy = h * (0.64f + s * 0.09f) - sh * 0.5f - smoothMouse.y * 10f * u;
            GUI.color = new Color(0.86f, 0.78f, 0.68f, (light ? 0.055f : 0.075f) * (1f - s * 0.15f));
            GUI.DrawTexture(new Rect(sx, sy, sw, sh), texSmoke);
        }

        // 2. Rising embers & sunlit dust motes with parallax
        for (int i = 0; i < Total; i++)
        {
            var p = pts[i];
            float px = p.x * w - smoothMouse.x * 26f * p.depth * u;
            float py = p.y * h - smoothMouse.y * 18f * p.depth * u;
            float sz = p.size * u;
            if (p.ember)
            {
                float flicker = 0.55f + 0.45f * Mathf.Sin(t * p.speed * 2.4f + p.phase);
                float fadeTop = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.02f, 0.28f, p.y));
                float fadeBot = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.02f, 0.85f, p.y));
                float a = flicker * fadeTop * fadeBot * (light ? 0.62f : 0.78f) * p.depth;
                // Warm amber-orange core to gold
                float g = Mathf.Lerp(0.38f, 0.78f, flicker);
                GUI.color = new Color(1f, g, 0.18f, a);
                // Slight diagonal stretch along drift direction
                GUI.DrawTexture(new Rect(px - sz * 0.6f, py - sz * 0.5f, sz * 1.25f, sz), texSpark);
            }
            else
            {
                float pulse = 0.4f + 0.6f * Mathf.Sin(t * p.speed + p.phase);
                GUI.color = new Color(0.95f, 0.88f, 0.72f, pulse * (light ? 0.12f : 0.16f) * p.depth);
                GUI.DrawTexture(new Rect(px - sz * 0.5f, py - sz * 0.5f, sz, sz), texSpark);
            }
        }

        // 3. Ultra-subtle cinema film grain
        float gx = Mathf.Repeat(t * 7.3f, 1f), gy = Mathf.Repeat(t * 11.7f, 1f);
        GUI.color = new Color(1f, 1f, 1f, 0.022f);
        GUI.DrawTextureWithTexCoords(new Rect(0, 0, w, h), texGrain, new Rect(gx, gy, w / 256f, h / 256f));

        GUI.color = prevCol;
    }

    /// <summary>Draws the subtle Libyan tricolor tactical hairline and Benghazi Lighthouse live telemetry beacon.</summary>
    public static void DrawTacticalIdentity(float w, float h, bool showTelemetry)
    {
        if (Event.current.type != EventType.Repaint) return;
        float u = UiKit.U;

        // Ultra-thin muted Libyan national tricolor accent centered at the very bottom edge (2 px high)
        float barW = Mathf.Min(w * 0.22f, 340f * u), barH = Mathf.Max(2f, 2f * u);
        float bx = (w - barW) * 0.5f, by = h - barH;
        float third = barW / 3f;
        UiKit.Fill(new Rect(bx, by, third, barH), LibyaRed, 0f);
        UiKit.Fill(new Rect(bx + third, by, third, barH), LibyaBlack, 0f);
        UiKit.Fill(new Rect(bx + third * 2f, by, third, barH), LibyaGreen, 0f);

        if (!showTelemetry) return;

        // Quiet pulsing live comms beacon + real Benghazi Lighthouse GPS coordinates in the bottom corner opposite Music button
        float pad = h * 0.022f, th = h * 0.028f, tw = h * 0.44f;
        float tx = Loc.IsArabic ? w - tw - pad : pad;
        float ty = h - th - pad * 0.9f;
        float pulse = 0.45f + 0.55f * Mathf.Sin(Time.unscaledTime * 2.6f);
        float dot = Mathf.Max(5f, 6f * u);
        float dotX = Loc.IsArabic ? tx + tw - dot : tx;
        UiKit.Fill(new Rect(dotX, ty + (th - dot) * 0.5f, dot, dot), new Color(UiKit.Emerald.r, UiKit.Emerald.g, UiKit.Emerald.b, pulse), dot * 0.5f);

        var st = new GUIStyle(UiKit.StMicroLead)
        {
            font = UiKit.EnFont,
            alignment = Loc.IsArabic ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft,
            fontSize = Mathf.Max(10, Mathf.RoundToInt(h * 0.0125f))
        };
        var lr = Loc.IsArabic ? new Rect(tx, ty, tw - dot - 8f * u, th) : new Rect(tx + dot + 8f * u, ty, tw - dot - 8f * u, th);
        UiKit.LabelShadow(lr, "32.1235° N · 20.0628° E   ·   BENGHAZI LIGHTHOUSE", st, new Color(0.76f, 0.80f, 0.84f, 0.58f), 1f);
        GUI.color = Color.white;
    }
}
